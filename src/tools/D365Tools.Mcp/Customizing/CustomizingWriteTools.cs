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
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// <c>ribbon_import</c>: replaces the <c>RibbonDiffXml</c> of a table in Dev. The preview checks the XML (well-formed,
/// required sections, unique ids, defined labels), that every command and rule it uses exists in the diff or the
/// merged ribbon (one roundtrip) and that the web resources it names exist (one query). The write publishes the table,
/// exports the developer solution, imports a minimal unmanaged zip with only the table and its new ribbon (no columns,
/// forms or views, so nothing else changes) and publishes again.
/// </summary>
internal sealed class RibbonImportTool() : WriteTool("ribbon_import", Toolset.Customizing, devOnly: true)
{
    private const string XmlArgument = "ribbonDiffXml";

    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (info, _) = await MetadataLookup.TableAsync(context, arguments.RequiredString(CustomizingSupport.TableArgument), cancellationToken);
        var table = info.Name;
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var ribbon = RibbonDiff.Parse(arguments.RequiredString(XmlArgument));
        var merged = await RibbonExportTool.MergedAsync(context, table, cancellationToken);
        ribbon.CheckReferences(merged.Commands, merged.Rules);
        await EnsureWebResourcesAsync(context, ribbon.WebResources, cancellationToken);
        var summary = ribbon.Summary;
        var details = new JsonObject
        {
            ["solution"] = solution,
            ["customActions"] = summary.CustomActions,
            ["hideCustomActions"] = summary.HideCustomActions,
            ["commands"] = JsonProperties.Array(summary.Commands),
            ["rules"] = summary.Rules,
            ["labels"] = summary.Labels,
            ["webResources"] = JsonProperties.Array(ribbon.WebResources),
        };
        var target = new ChoiceTarget(table, null, null);
        return new WritePlan(Descriptor.Name, table, null, details, async (writer, token) =>
        {
            await CustomizingSupport.PublishAsync(writer, target, token);
            var exported = await CustomizingSupport.ExportAsync(context.Reader, solution, token);
            await CustomizingSupport.ImportAsync(writer, exported.ForRibbon(table, ribbon), target, token);
            return Guid.Empty;
        })
        {
            Outcome = CustomizingSupport.Outcome(target),
        };
    }

    private static async Task EnsureWebResourcesAsync(ToolContext context, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        if (names.Count == 0)
        {
            return;
        }

        var query = new QueryExpression("webresource") { ColumnSet = new ColumnSet("name"), TopCount = names.Count };
        query.Criteria.AddCondition("name", ConditionOperator.In, [.. names]);
        var found = (await context.Reader.RetrieveMultipleAsync(query, cancellationToken)).Entities
            .Select(entity => entity.GetAttributeValue<string>("name"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = names.FirstOrDefault(name => !found.Contains(name));
        if (missing is not null)
        {
            throw new D365Exception(CustomizingErrorKeys.RibbonWebResourceUnknown, new TranslationArgument("name", missing));
        }
    }
}

/// <summary>
/// <c>set_labels</c>: changes the display name and description of a column, and the labels and descriptions of its
/// options (or of a global choice's options), per language. Languages must be provisioned. Column labels are sent as
/// the full set (current texts with the new ones laid over them) with <c>UpdateAttribute</c>, option labels with
/// <c>UpdateOptionValue</c> (merging labels); then the table and, for a global choice, the choice is published.
/// </summary>
internal sealed class SetLabelsTool() : WriteTool("set_labels", Toolset.Customizing, devOnly: true)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var languages = await CustomizingSupport.LanguagesAsync(context, cancellationToken);
        var solution = arguments.OptionalString(CustomizingSupport.SolutionArgument);
        var options = arguments.OptionalObjects("options");
        var column = arguments.OptionalString(CustomizingSupport.OptionSetArgument) is null
            ? await ColumnPlan.ReadAsync(arguments, context, languages, cancellationToken)
            : null;
        var choice = options.Count == 0 ? null : await CustomizingSupport.ChoiceAsync(arguments, context, cancellationToken);
        var plan = new LabelPlan(column, choice, OptionChange.Read(options, choice, languages), solution);
        if (plan.IsEmpty)
        {
            throw ToolArguments.Missing("displayName");
        }

        return new WritePlan(Descriptor.Name, plan.Table, null, plan.Details(), plan.ExecuteAsync)
        {
            Columns = column is null ? null : [column.Column],
            Outcome = CustomizingSupport.Outcome(plan.Published),
        };
    }

    private sealed record LabelPlan(ColumnPlan? Column, ChoiceState? Choice, IReadOnlyList<OptionChange> Options, string? Solution)
    {
        public bool IsEmpty => Options.Count == 0 && Column?.IsEmpty != false;

        public string? Table => Column?.Table;

        public ChoiceTarget Published => new(Table, null, Choice?.Global);

        public JsonObject Details()
        {
            var details = new JsonObject();
            Column?.AddPreview(details);
            if (Choice?.Global is { } global)
            {
                details[ChoiceTargetField] = global;
            }

            if (Options.Count > 0)
            {
                details["options"] = new JsonArray([.. Options.Select(change => (JsonNode)change.Preview())]);
            }

            return details;
        }

        public async Task<Guid> ExecuteAsync(IDataverseWriter writer, CancellationToken cancellationToken)
        {
            await (Column?.SendAsync(writer, Solution, cancellationToken) ?? Task.CompletedTask);
            foreach (var change in Options)
            {
                await writer.ExecuteAsync(change.Request(Choice!, Solution), cancellationToken);
            }

            await CustomizingSupport.PublishAsync(writer, Published, cancellationToken);
            return Guid.Empty;
        }
    }
}

/// <summary>
/// <c>set_external_values</c>: sets the external values of options of a choice column or a global choice, several at
/// once. The platform offers no message for this, so the write publishes the choice, exports the developer solution,
/// imports a minimal unmanaged zip with only the choice (for a column: the table with only that column) carrying the
/// new values and publishes again.
/// </summary>
internal sealed class SetExternalValuesTool() : WriteTool("set_external_values", Toolset.Customizing, devOnly: true)
{
    private const string ValuesArgument = "values";

    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var choice = await CustomizingSupport.ChoiceAsync(arguments, context, cancellationToken);
        var values = Values(arguments);
        var target = choice.Global is { } global ? new ChoiceTarget(null, null, global) : choice.Target;
        var details = new JsonObject
        {
            ["solution"] = solution,
            ["values"] = new JsonArray([.. values.Select(pair => (JsonNode)Preview(choice, pair.Key, pair.Value))]),
        };
        if (choice.Target.Column is { } column)
        {
            details["column"] = column;
        }

        if (choice.Global is not null)
        {
            details[WriteTool.ChoiceTargetField] = choice.Global;
        }

        return new WritePlan(Descriptor.Name, choice.Target.Table, null, details, async (writer, token) =>
        {
            await CustomizingSupport.PublishAsync(writer, target, token);
            var exported = await CustomizingSupport.ExportAsync(context.Reader, solution, token);
            await CustomizingSupport.ImportAsync(writer, exported.ForExternalValues(target, values), target, token);
            return Guid.Empty;
        })
        {
            Columns = choice.Target.Column is { } name ? [name] : null,
            Outcome = CustomizingSupport.Outcome(target),
        };
    }

    private static Dictionary<int, string> Values(ToolArguments arguments)
    {
        var items = arguments.OptionalObjects(ValuesArgument);
        var values = new Dictionary<int, string>();
        foreach (var item in items.Count > 0 ? items : throw ToolArguments.Missing(ValuesArgument))
        {
            var value = JsonProperties.Int(item, "value", ValuesArgument);
            values[value] = JsonProperties.Optional(item, "externalValue") is { ValueKind: JsonValueKind.String } text
                ? text.GetString()!
                : throw ToolArguments.Invalid(ValuesArgument);
        }

        return values.Count == items.Count ? values : throw ToolArguments.Invalid(ValuesArgument);
    }

    private static JsonObject Preview(ChoiceState choice, int value, string external)
    {
        var option = OptionChange.Known(choice, value);
        var entry = new JsonObject { ["value"] = value, ["label"] = option.Label?.UserLocalizedLabel?.Label };
        if (!string.IsNullOrEmpty(option.ExternalValue))
        {
            entry["current"] = option.ExternalValue;
        }

        entry["new"] = external;
        return entry;
    }
}

/// <summary>The planned label change of a column for <c>set_labels</c>.</summary>
internal sealed class ColumnPlan
{
    private readonly AttributeMetadata _definition;
    private readonly LabelChange _displayName;
    private readonly LabelChange _description;

    private ColumnPlan(string table, AttributeMetadata definition, LabelChange displayName, LabelChange description)
    {
        Table = table;
        _definition = definition;
        _displayName = displayName;
        _description = description;
    }

    /// <summary>Gets the table.</summary>
    public string Table { get; }

    /// <summary>Gets the column.</summary>
    public string Column => _definition.LogicalName;

    /// <summary>Gets a value indicating whether neither display name nor description changes.</summary>
    public bool IsEmpty => _displayName.IsEmpty && _description.IsEmpty;

    /// <summary>Reads the column and the new texts.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="context">The call context.</param>
    /// <param name="languages">The provisioned languages.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The plan.</returns>
    public static async Task<ColumnPlan> ReadAsync(ToolArguments arguments, ToolContext context, IReadOnlyList<int> languages, CancellationToken cancellationToken)
    {
        var (table, _, definition) = await CustomizingSupport.ColumnAsync(
            context, arguments.RequiredString(CustomizingSupport.TableArgument), arguments.RequiredString(CustomizingSupport.ColumnArgument), cancellationToken);
        return new ColumnPlan(
            table,
            definition,
            LabelChange.Read(arguments.Optional("displayName"), "displayName", languages),
            LabelChange.Read(arguments.Optional("description"), "description", languages));
    }

    /// <summary>Adds the preview fields.</summary>
    /// <param name="details">The preview details.</param>
    public void AddPreview(JsonObject details)
    {
        details["column"] = Column;
        if (!_displayName.IsEmpty)
        {
            details["displayName"] = _displayName.Preview(_definition.DisplayName);
        }

        if (!_description.IsEmpty)
        {
            details["description"] = _description.Preview(_definition.Description);
        }
    }

    /// <summary>Sends the label change, when there is one.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="solution">The solution to add the column to, if any.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public async Task SendAsync(IDataverseWriter writer, string? solution, CancellationToken cancellationToken)
    {
        if (IsEmpty)
        {
            return;
        }

        _definition.DisplayName = _displayName.Apply(_definition.DisplayName);
        _definition.Description = _description.Apply(_definition.Description);
        var request = new UpdateAttributeRequest { EntityName = Table, Attribute = _definition, MergeLabels = true };
        if (solution is not null)
        {
            request.SolutionUniqueName = solution;
        }

        await writer.ExecuteAsync(request, cancellationToken);
    }
}

/// <summary>The planned label change of one option for <c>set_labels</c>.</summary>
/// <param name="Option">The current option.</param>
/// <param name="Label">The new label texts.</param>
/// <param name="Description">The new description texts.</param>
internal sealed record OptionChange(OptionMetadata Option, LabelChange Label, LabelChange Description)
{
    private const string Argument = "options";

    /// <summary>Reads the option changes.</summary>
    /// <param name="items">The <c>options</c> argument items.</param>
    /// <param name="choice">The choice, when there are items.</param>
    /// <param name="languages">The provisioned languages.</param>
    /// <returns>The changes.</returns>
    public static IReadOnlyList<OptionChange> Read(IReadOnlyList<JsonElement> items, ChoiceState? choice, IReadOnlyList<int> languages)
    {
        var changes = items.Select(item => new OptionChange(
            Known(choice!, JsonProperties.Int(item, "value", Argument)),
            LabelChange.Read(JsonProperties.Optional(item, "label"), Argument, languages),
            LabelChange.Read(JsonProperties.Optional(item, "description"), Argument, languages))).ToList();
        JsonProperties.EnsureDistinct([.. changes.Select(change => change.Option.Value ?? 0)], Argument);
        return changes.Any(change => change.Label.IsEmpty && change.Description.IsEmpty) ? throw ToolArguments.Invalid(Argument) : changes;
    }

    /// <summary>Returns the option of the choice with the value.</summary>
    /// <param name="choice">The choice.</param>
    /// <param name="value">The value.</param>
    /// <returns>The option.</returns>
    public static OptionMetadata Known(ChoiceState choice, int value) =>
        choice.Options.FirstOrDefault(option => option.Value == value)
            ?? throw new D365Exception(CustomizingErrorKeys.OptionUnknown, new TranslationArgument("choice", choice.Target.Name), new TranslationArgument("value", value));

    /// <summary>The preview of the change.</summary>
    /// <returns>The preview.</returns>
    public JsonObject Preview()
    {
        var entry = new JsonObject { ["value"] = Option.Value };
        if (!Label.IsEmpty)
        {
            entry["label"] = Label.Preview(Option.Label);
        }

        if (!Description.IsEmpty)
        {
            entry["description"] = Description.Preview(Option.Description);
        }

        return entry;
    }

    /// <summary>The request: the full label (and description, when changed) with merging, on the column or the global choice.</summary>
    /// <param name="choice">The choice.</param>
    /// <param name="solution">The solution, if any.</param>
    /// <returns>The request.</returns>
    public UpdateOptionValueRequest Request(ChoiceState choice, string? solution)
    {
        var request = new UpdateOptionValueRequest { Value = Option.Value ?? 0, Label = Label.Apply(Option.Label), MergeLabels = true };
        if (!Description.IsEmpty)
        {
            request.Description = Description.Apply(Option.Description);
        }

        if (choice.Global is { } global)
        {
            request.OptionSetName = global;
        }
        else
        {
            request.EntityLogicalName = choice.Target.Table;
            request.AttributeLogicalName = choice.Target.Column;
        }

        if (solution is not null)
        {
            request.SolutionUniqueName = solution;
        }

        return request;
    }
}
