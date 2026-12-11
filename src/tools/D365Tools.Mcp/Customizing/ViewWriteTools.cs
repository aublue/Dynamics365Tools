// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tools;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// <c>create_view</c>: creates a public view of a table in Dev, from structured content, from raw FetchXML and layout,
/// or as a copy of another view of the table with optional changes. The view is checked against the metadata, added to
/// the developer solution, made the default view when asked, and the table is published.
/// </summary>
internal sealed class CreateViewTool() : WriteTool("create_view", Toolset.Customizing, devOnly: true)
{
    private const string CopyArgument = "copyFrom";

    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (info, _) = await MetadataLookup.TableAsync(context, arguments.RequiredString(CustomizingSupport.TableArgument), cancellationToken);
        var table = info.Name;
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var spec = ViewArguments.Spec(arguments);
        var copy = await SourceAsync(arguments, context, table, cancellationToken);
        var query = copy is not null
            ? ViewArguments.Apply(arguments, copy.Query, spec)
            : await NewQueryAsync(arguments, context, table, spec, cancellationToken);
        ViewChecks.Check(query, table, ViewQueryTypes.Public, await ViewSupport.SchemaAsync(context, query.Tables, cancellationToken));
        var change = await new ViewTexts(arguments, context, cancellationToken).ChangeAsync(table, solution, null);
        if (change.Name is null)
        {
            throw ToolArguments.Missing(ViewRecord.NameColumn);
        }

        var details = new JsonObject { ["solution"] = solution };
        if (copy is not null)
        {
            details[CopyArgument] = new JsonObject { ["id"] = copy.Id.ToString(), ["name"] = copy.Name };
        }

        change.AddPreview(details, null);
        details["view"] = ViewSupport.Shape(query);
        return new WritePlan(Descriptor.Name, table, null, details, async (writer, token) =>
        {
            var entity = new Entity(ViewRecord.Entity)
            {
                [ViewRecord.TableColumn] = table,
                [ViewRecord.QueryTypeColumn] = ViewQueryTypes.Public,
                [ViewRecord.FetchColumn] = query.FetchXml,
                [ViewRecord.LayoutColumn] = query.LayoutXml,
            };
            change.Apply(entity, creating: true);
            var id = await writer.CreateAsync(entity, token);
            await change.FinishAsync(writer, id, token);
            return id;
        })
        {
            Outcome = CustomizingSupport.Outcome(change.Target),
        };
    }

    private static async Task<ViewRecord?> SourceAsync(ToolArguments arguments, ToolContext context, string table, CancellationToken cancellationToken)
    {
        if (!arguments.Has(CopyArgument))
        {
            return null;
        }

        var source = await ViewRecord.ReadAsync(context, arguments.RequiredGuid(CopyArgument), cancellationToken);
        return string.Equals(source.Table, table, StringComparison.OrdinalIgnoreCase)
            ? source
            : throw new D365Exception(McpErrorKeys.ViewOtherTable, new TranslationArgument("view", source.Name), new TranslationArgument("table", source.Table));
    }

    private static async Task<ViewQuery> NewQueryAsync(ToolArguments arguments, ToolContext context, string table, ViewSpec spec, CancellationToken cancellationToken)
    {
        if (ViewArguments.HasRaw(arguments))
        {
            return ViewQuery.Parse(arguments.RequiredString(ViewArguments.FetchArgument), arguments.RequiredString(ViewArguments.LayoutArgument));
        }

        if (spec.Columns is null)
        {
            throw ToolArguments.Missing("columns");
        }

        var schema = await ViewSupport.SchemaAsync(context, [table], cancellationToken);
        var root = schema.Table(table) ?? throw new D365Exception(CustomizingErrorKeys.ViewTableUnknown, new TranslationArgument("table", table));
        return ViewQuery.Empty(root).Apply(spec);
    }
}

/// <summary>
/// <c>update_view</c>: changes a system view in Dev: structured sections (columns with widths and order, sort, filter,
/// linked tables) or raw FetchXML and layout, the name and description (one text or texts per language), and makes a
/// public view the default. The result is checked against the metadata (quick find rules for the quick find view);
/// the preview shows each changed section before and after. The view is added to the developer solution and the
/// table is published.
/// </summary>
internal sealed class UpdateViewTool() : WriteTool("update_view", Toolset.Customizing, devOnly: true)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var view = (await ViewRecord.ReadAsync(context, arguments.RequiredGuid(ViewSupport.ViewArgument), cancellationToken)).EnsureCustomizable();
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var query = ViewArguments.Apply(arguments, view.Query, ViewArguments.Spec(arguments));
        ViewChecks.Check(query, view.Table, view.QueryType, await ViewSupport.SchemaAsync(context, query.Tables, cancellationToken));
        var change = await new ViewTexts(arguments, context, cancellationToken).ChangeAsync(view.Table, solution, view);
        var changes = Changes(view.Query, query);
        change.AddPreview(changes, view);
        if (changes.Count == 0)
        {
            throw ToolArguments.Missing("columns");
        }

        var details = new JsonObject { ["view"] = view.Id.ToString(), ["name"] = view.Name, ["queryType"] = ViewQueryTypes.Name(view.QueryType), ["solution"] = solution, ["changes"] = changes };
        var queryChanged = query.FetchXml != view.Query.FetchXml || query.LayoutXml != view.Query.LayoutXml;
        return new WritePlan(Descriptor.Name, view.Table, null, details, async (writer, token) =>
        {
            var entity = new Entity(ViewRecord.Entity, view.Id);
            if (queryChanged)
            {
                entity[ViewRecord.FetchColumn] = query.FetchXml;
                entity[ViewRecord.LayoutColumn] = query.LayoutXml;
            }

            change.Apply(entity, creating: false);
            if (entity.Attributes.Count > 0)
            {
                await writer.UpdateAsync(entity, token);
            }

            await change.FinishAsync(writer, view.Id, token);
            return Guid.Empty;
        })
        {
            Outcome = CustomizingSupport.Outcome(change.Target),
        };
    }

    /// <summary>The sections of the structured model that differ, each with the current and the new content.</summary>
    /// <param name="current">The current query.</param>
    /// <param name="next">The new query.</param>
    /// <returns>The changes.</returns>
    internal static JsonObject Changes(ViewQuery current, ViewQuery next)
    {
        var before = ViewSupport.Shape(current);
        var changes = new JsonObject();
        foreach (var (key, value) in ViewSupport.Shape(next))
        {
            if (!JsonNode.DeepEquals(before[key], value))
            {
                changes[key] = new JsonObject { ["current"] = before[key]?.DeepClone(), ["new"] = value?.DeepClone() };
            }
        }

        return changes;
    }
}

/// <summary>
/// <c>delete_view</c>: deletes a custom public view in Dev. Views of other types, managed views, the default view and
/// views the system requires are refused. The table is published afterwards.
/// </summary>
internal sealed class DeleteViewTool() : WriteTool("delete_view", Toolset.Customizing, devOnly: true)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var view = (await ViewRecord.ReadAsync(context, arguments.RequiredGuid(ViewSupport.ViewArgument), cancellationToken)).EnsurePublic();
        var refusal = view switch
        {
            { Managed: true } => McpErrorKeys.ViewManaged,
            { IsDefault: true } => McpErrorKeys.ViewIsDefault,
            { CanBeDeleted: false } => McpErrorKeys.ViewSystemRequired,
            _ => (TranslationKey?)null,
        };
        if (refusal is { } key)
        {
            throw new D365Exception(key, new TranslationArgument("view", view.Name));
        }

        var details = new JsonObject { ["view"] = view.Id.ToString(), ["name"] = view.Name };
        return new WritePlan(Descriptor.Name, view.Table, null, details, async (writer, token) =>
        {
            await writer.DeleteAsync(ViewRecord.Entity, view.Id, token);
            await CustomizingSupport.PublishAsync(writer, new ChoiceTarget(view.Table, null, null), token);
            return Guid.Empty;
        })
        {
            Outcome = CustomizingSupport.Outcome(new ChoiceTarget(view.Table, null, null)),
        };
    }
}

/// <summary>
/// <c>set_default_view</c>: makes an active public view the default view of its table in Dev. The platform keeps the
/// former default flagged, so the tool clears it explicitly; both views go into the developer solution, so the
/// exported solution has exactly one default. The table is published afterwards.
/// </summary>
internal sealed class SetDefaultViewTool() : WriteTool("set_default_view", Toolset.Customizing, devOnly: true)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var view = (await ViewRecord.ReadAsync(context, arguments.RequiredGuid(ViewSupport.ViewArgument), cancellationToken)).EnsureCustomizable();
        ViewTexts.EnsureDefaultable(view);

        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var others = await ViewSupport.OtherDefaultsAsync(context, view.Table, view.Id, cancellationToken);
        var details = new JsonObject { ["view"] = view.Id.ToString(), ["name"] = view.Name, ["solution"] = solution };
        ViewTexts.AddDefault(details, makeDefault: true, others);
        return new WritePlan(Descriptor.Name, view.Table, null, details, async (writer, token) =>
        {
            await writer.UpdateAsync(new Entity(ViewRecord.Entity, view.Id) { [ViewRecord.DefaultColumn] = true }, token);
            await ViewSupport.ClearDefaultsAsync(writer, others, solution, token);
            await ViewSupport.AddToSolutionAsync(writer, view.Id, solution, token);
            await CustomizingSupport.PublishAsync(writer, new ChoiceTarget(view.Table, null, null), token);
            return Guid.Empty;
        })
        {
            Outcome = CustomizingSupport.Outcome(new ChoiceTarget(view.Table, null, null)),
        };
    }
}

/// <summary>
/// Reads the name and description arguments of the view write tools: one text (the user's language) or texts per
/// provisioned language. The languages are read at most once per call.
/// </summary>
internal sealed class ViewTexts(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
{
    private const string DefaultArgument = "isDefault";

    private IReadOnlyList<int>? _languages;

    /// <summary>Reads the <c>isDefault</c> argument; only <see langword="true"/> is a change.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>Whether the view becomes the default.</returns>
    public static bool IsDefault(ToolArguments arguments) =>
        arguments.Has(DefaultArgument) && !arguments.Flag(DefaultArgument) ? throw ToolArguments.Invalid(DefaultArgument) : arguments.Flag(DefaultArgument);

    /// <summary>Adds the default change to a preview: the flag and the views that stop being the default.</summary>
    /// <param name="details">The preview.</param>
    /// <param name="makeDefault">Whether the view becomes the default.</param>
    /// <param name="others">The current default views.</param>
    public static void AddDefault(JsonObject details, bool makeDefault, IReadOnlyList<ViewRecord> others)
    {
        if (!makeDefault)
        {
            return;
        }

        details["isDefault"] = true;
        details["previousDefault"] = new JsonArray([.. others.Select(other => (JsonNode)new JsonObject { ["id"] = other.Id.ToString(), ["name"] = other.Name })]);
    }

    /// <summary>
    /// Reads the name, description and default arguments. Making a view the default needs an active public view and
    /// reads the current default views (one query).
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="solution">The developer solution.</param>
    /// <param name="view">The existing view, or null for a new view.</param>
    /// <returns>The change.</returns>
    public async Task<ViewChange> ChangeAsync(string table, string solution, ViewRecord? view)
    {
        var id = view?.Id;
        var makeDefault = MakesDefault(view);
        return new ViewChange(table, solution)
        {
            Name = await ReadAsync(ViewRecord.NameColumn, id),
            Description = await ReadAsync(ViewRecord.DescriptionColumn, id),
            MakeDefault = makeDefault,
            Others = makeDefault ? await ViewSupport.OtherDefaultsAsync(context, table, id ?? Guid.Empty, cancellationToken) : [],
        };
    }

    // isDefault on a view that is the default already changes nothing.
    private bool MakesDefault(ViewRecord? view)
    {
        if (!IsDefault(arguments) || view?.IsDefault == true)
        {
            return false;
        }

        if (view is not null)
        {
            EnsureDefaultable(view);
        }

        return true;
    }

    /// <summary>Checks that a view can become the default: public and active.</summary>
    /// <param name="view">The view.</param>
    public static void EnsureDefaultable(ViewRecord view)
    {
        view.EnsurePublic();
        if (!view.Active)
        {
            throw new D365Exception(McpErrorKeys.ViewInactive, new TranslationArgument("view", view.Name));
        }
    }

    /// <summary>Reads the name or description argument.</summary>
    /// <param name="column">The column, which is also the argument name.</param>
    /// <param name="id">The existing view whose labels are read for texts per language, or null for a new view.</param>
    /// <returns>The change, or null when the argument is absent.</returns>
    public async Task<ViewText?> ReadAsync(string column, Guid? id)
    {
        if (arguments.Optional(column) is not { } value)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return new ViewText(column, arguments.RequiredString(column), null, null);
        }

        _languages ??= await CustomizingSupport.LanguagesAsync(context, cancellationToken);
        var change = LabelChange.Read(value, column, _languages);
        var current = id is { } view ? await ViewSupport.LabelsAsync(context, view, column, cancellationToken) : null;
        return change.IsEmpty ? throw ToolArguments.Invalid(column) : new ViewText(column, null, change, current);
    }
}

/// <summary>A new name or description of a view: one text, or texts per language laid over the current labels.</summary>
/// <param name="Column">The column.</param>
/// <param name="Plain">The text for the user's language, or null.</param>
/// <param name="Labels">The texts per language, or null.</param>
/// <param name="Current">The current labels, for an existing view.</param>
internal sealed record ViewText(string Column, string? Plain, LabelChange? Labels, Label? Current)
{
    /// <summary>The preview of the change.</summary>
    /// <param name="current">The current text in the user's language, or null.</param>
    /// <returns>The preview.</returns>
    public JsonNode Preview(string? current)
    {
        if (Labels is not null)
        {
            return Labels.Preview(Current);
        }

        var entry = new JsonObject();
        if (current is not null)
        {
            entry["current"] = current;
        }

        entry["new"] = Plain;
        return entry;
    }

    /// <summary>Adds the preview under the column name.</summary>
    /// <param name="details">The preview.</param>
    /// <param name="current">The current text in the user's language, or null.</param>
    public void AddPreview(JsonObject details, string? current) => details[Column] = Preview(current);

    /// <summary>Sets the column: the plain text, or for a new view the first of the texts per language.</summary>
    /// <param name="entity">The view row.</param>
    /// <param name="creating">Whether the view is created.</param>
    public void Apply(Entity entity, bool creating)
    {
        if (Plain is not null)
        {
            entity[Column] = Plain;
        }
        else if (creating)
        {
            entity[Column] = Labels!.Apply(null).LocalizedLabels[0].Label;
        }
    }

    /// <summary>Sends the texts per language with <c>SetLocLabels</c>, other languages keeping theirs.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="id">The view id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public Task SendAsync(IDataverseWriter writer, Guid id, CancellationToken cancellationToken) =>
        Labels is null
            ? Task.CompletedTask
            : writer.ExecuteAsync(
                new SetLocLabelsRequest { EntityMoniker = new EntityReference(ViewRecord.Entity, id), AttributeName = Column, Labels = [.. Labels.Apply(Current).LocalizedLabels] },
                cancellationToken);
}

/// <summary>The changes of a view besides its query: name, description and the default flag, and what follows every view write.</summary>
/// <param name="Table">The table.</param>
/// <param name="Solution">The developer solution.</param>
internal sealed record ViewChange(string Table, string Solution)
{
    /// <summary>Gets the new name, if any.</summary>
    public ViewText? Name { get; init; }

    /// <summary>Gets the new description, if any.</summary>
    public ViewText? Description { get; init; }

    /// <summary>Gets a value indicating whether the view becomes the default view.</summary>
    public bool MakeDefault { get; init; }

    /// <summary>Gets the current default views that stop being the default.</summary>
    public IReadOnlyList<ViewRecord> Others { get; init; } = [];

    /// <summary>Gets the published table.</summary>
    public ChoiceTarget Target => new(Table, null, null);

    /// <summary>Adds the preview fields.</summary>
    /// <param name="details">The preview.</param>
    /// <param name="view">The existing view, or null for a new view.</param>
    public void AddPreview(JsonObject details, ViewRecord? view)
    {
        Name?.AddPreview(details, view?.Name);
        Description?.AddPreview(details, view?.Description);
        ViewTexts.AddDefault(details, MakeDefault, Others);
    }

    /// <summary>Sets the changed columns of the view row.</summary>
    /// <param name="entity">The view row.</param>
    /// <param name="creating">Whether the view is created.</param>
    public void Apply(Entity entity, bool creating)
    {
        Name?.Apply(entity, creating);
        Description?.Apply(entity, creating);
        if (MakeDefault)
        {
            entity[ViewRecord.DefaultColumn] = true;
        }
    }

    /// <summary>Sends the labels per language, clears the former default, adds the view to the solution and publishes the table.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="id">The view id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public async Task FinishAsync(IDataverseWriter writer, Guid id, CancellationToken cancellationToken)
    {
        await (Name?.SendAsync(writer, id, cancellationToken) ?? Task.CompletedTask);
        await (Description?.SendAsync(writer, id, cancellationToken) ?? Task.CompletedTask);
        await ViewSupport.ClearDefaultsAsync(writer, Others, Solution, cancellationToken);
        await ViewSupport.AddToSolutionAsync(writer, id, Solution, cancellationToken);
        await CustomizingSupport.PublishAsync(writer, Target, cancellationToken);
    }
}
