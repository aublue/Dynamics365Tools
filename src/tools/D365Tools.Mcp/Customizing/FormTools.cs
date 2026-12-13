// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tools;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// <c>list_forms</c>: the system forms of a table with id, name, type, default flag, state and whether they are
/// managed and customizable. One query (plus the type code of the table).
/// </summary>
internal sealed class ListFormsTool : IMcpTool
{
    private const string TypeArgument = "type";

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("list_forms", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (table, _) = await MetadataLookup.TableAsync(context, arguments.RequiredString(CustomizingSupport.TableArgument), cancellationToken);
        var query = new QueryExpression(FormRecord.Entity) { ColumnSet = new ColumnSet(FormRecord.SummaryColumns) };
        query.Criteria.AddCondition(FormRecord.TableColumn, ConditionOperator.Equal, await ViewSupport.TypeCodeAsync(context, table.Name, cancellationToken));
        if (arguments.OptionalString(TypeArgument) is { } name)
        {
            query.Criteria.AddCondition(FormRecord.TypeColumn, ConditionOperator.Equal, FormTypes.Code(name) ?? throw ToolArguments.Invalid(TypeArgument));
        }

        query.AddOrder(FormRecord.TypeColumn, OrderType.Ascending);
        query.AddOrder(FormRecord.NameColumn, OrderType.Ascending);
        var rows = await context.Reader.RetrieveMultipleAsync(query, cancellationToken);
        var items = rows.Entities.Select(row => (JsonNode)FormRecord.From(row).Summary()).ToList();
        var (shaped, taken) = CustomizingSupport.Shape(new JsonObject { ["table"] = table.Name }, "forms", items, context.Settings.ResponseBudget);
        return new ToolResult(shaped, table.Name, taken, taken < items.Count);
    }
}

/// <summary>
/// <c>describe_form</c>: one form as the Unified Interface lays it out: tabs, their columns and sections, and per
/// section the layout mode, the column count and every control with its rendered column and row; an ASCII map of the
/// form; problems (duplicate ids, controls that are never rendered, unknown columns); the raw FormXml on request.
/// Two roundtrips: the form and the column metadata.
/// </summary>
internal sealed class DescribeFormTool : IMcpTool
{
    private const string TabArgument = "tab";
    private const string XmlArgument = "formXml";

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("describe_form", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var record = await FormRecord.ReadAsync(context, arguments.RequiredGuid(FormSupport.FormArgument), cancellationToken);
        var form = FormDocument.Parse(record.Xml!);
        var columns = await FormSupport.ColumnsAsync(context, record.Table, cancellationToken);
        var shape = new FormShape(FormSupport.Required(columns), form.FirstLanguage);
        var payload = record.Summary();
        payload["table"] = record.Table;
        if (arguments.OptionalString(TabArgument) is { } name)
        {
            var tab = form.FindTab(name) ?? throw new D365Exception(CustomizingErrorKeys.FormTabUnknown, new TranslationArgument("tab", name));
            payload["tabs"] = new JsonArray(shape.Tab(tab));
            payload["map"] = string.Join("\n", tab.Sections.SelectMany(section => FormMap.Section(section, shape.Required, shape.Language)));
        }
        else
        {
            shape.AddForm(payload, form);
            payload["map"] = FormMap.Render(form, shape.Required, shape.Language);
        }

        payload["problems"] = FormShape.Problems(FormChecks.Check(form, record.Table, columns));
        if (arguments.Flag(XmlArgument))
        {
            payload[XmlArgument] = record.Xml;
        }

        var length = McpJson.Text(payload).Length;
        return new ResponseBudget(context.Settings.ResponseBudget).Allows(length)
            ? new ToolResult(payload, record.Table)
            : throw new D365Exception(McpErrorKeys.CustomizingResponseTooLarge, new TranslationArgument("length", length), new TranslationArgument("budget", context.Settings.ResponseBudget));
    }
}

/// <summary>
/// <c>update_form</c>: changes a main, quick create or quick view form in Dev with a list of operations (add, move and
/// remove controls; set labels, flags and spans; add, change, move and remove sections and tabs). Every placement is
/// checked against the layout the Unified Interface renders; the preview shows the changed sections before and after
/// as ASCII grids, the new positions and the controls that moved because of the change. The form is added to the
/// developer solution and the table is published.
/// </summary>
internal sealed class UpdateFormTool() : WriteTool("update_form", Toolset.Customizing, devOnly: true)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var record = (await FormRecord.ReadAsync(context, arguments.RequiredGuid(FormSupport.FormArgument), cancellationToken)).EnsureEditable();
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var form = FormDocument.Parse(record.Xml!);
        var columns = await FormSupport.ColumnsAsync(context, record.Table, cancellationToken);
        var languages = FormArguments.NamesLanguages(arguments) ? await CustomizingSupport.LanguagesAsync(context, cancellationToken) : [];
        var (operations, views) = FormArguments.Read(arguments, new FormInputs(record.Table, columns, languages, form.FirstLanguage));
        await CheckViewsAsync(context, views, cancellationToken);
        var original = FormDocument.Parse(record.Xml!);
        var required = FormSupport.Required(columns);
        var result = FormEditor.Apply(form, operations, new FormEditOptions(required, () => "{" + Guid.NewGuid() + "}"));
        var details = new JsonObject
        {
            ["form"] = new JsonObject { ["id"] = record.Id.ToString(), ["name"] = record.Name, ["type"] = FormTypes.Name(record.Type) },
            ["solution"] = solution,
        };
        FormPreview.Add(details, original, form, result, new FormShape(required, form.FirstLanguage));
        var warnings = FormShape.Problems(FormChecks.Check(form, record.Table, columns));
        if (warnings.Count > 0)
        {
            details["warnings"] = warnings;
        }

        var xml = form.Xml;
        return new WritePlan(Descriptor.Name, record.Table, null, details, async (writer, token) =>
        {
            await writer.UpdateAsync(new Entity(FormRecord.Entity, record.Id) { [FormRecord.XmlColumn] = xml }, token);
            await FormSupport.AddToSolutionAsync(writer, record.Id, solution, token);
            await CustomizingSupport.PublishAsync(writer, new ChoiceTarget(record.Table, null, null), token);
            return Guid.Empty;
        })
        {
            Outcome = CustomizingSupport.Outcome(new ChoiceTarget(record.Table, null, null)),
        };
    }

    // A subgrid shows the records of its table through a view of that table.
    private static async Task CheckViewsAsync(ToolContext context, IReadOnlyList<FormSubgridView> views, CancellationToken cancellationToken)
    {
        foreach (var subgrid in views)
        {
            context.Settings.Access.EnsureTable(subgrid.Table);
            var entity = await context.Reader.RetrieveAsync(ViewRecord.Entity, subgrid.View, new ColumnSet(ViewRecord.NameColumn, ViewRecord.TableColumn), cancellationToken);
            var view = ViewRecord.From(entity, withQuery: false);
            if (!string.Equals(view.Table, subgrid.Table, StringComparison.OrdinalIgnoreCase))
            {
                throw new D365Exception(McpErrorKeys.FormViewOtherTable, new TranslationArgument("view", view.Name), new TranslationArgument("table", view.Table), new TranslationArgument("subgrid", subgrid.Table));
            }
        }
    }
}

/// <summary>The preview of a form change: the changed sections before and after, new positions and moved controls.</summary>
internal static class FormPreview
{
    /// <summary>Adds the preview fields.</summary>
    /// <param name="details">The preview.</param>
    /// <param name="original">The form before the change.</param>
    /// <param name="form">The form after the change.</param>
    /// <param name="result">The result of the edit.</param>
    /// <param name="shape">The required columns and the label language.</param>
    public static void Add(JsonObject details, FormDocument original, FormDocument form, FormEditResult result, FormShape shape)
    {
        var placed = result.Placed.Select(position => position.Control).ToHashSet(StringComparer.OrdinalIgnoreCase);
        details["sections"] = new JsonArray([.. result.Sections.Select(name => (JsonNode)Section(name, original, form, shape))]);
        details["placed"] = new JsonArray([.. result.Placed.Select(position => (JsonNode)Position(position))]);
        var shifted = result.Sections.SelectMany(name => Shifted(name, original, form, placed)).ToList();
        if (shifted.Count > 0)
        {
            details["shifted"] = new JsonArray([.. shifted]);
        }

        if (result.RemovedRequired.Count > 0)
        {
            details["removedRequired"] = JsonProperties.Array(result.RemovedRequired);
        }
    }

    /// <summary>The shown positions of the controls of a section, as <c>column.row</c>.</summary>
    /// <param name="section">The section, or null.</param>
    /// <returns>The positions by control name.</returns>
    internal static Dictionary<string, string> Positions(FormSection? section) =>
        section is null
            ? []
            : FormLayout.Resolve(section).Shown.ToDictionary(placement => placement.Cell.Name, placement => FormShape.Slot(placement), StringComparer.OrdinalIgnoreCase);

    private static JsonObject Section(string name, FormDocument original, FormDocument form, FormShape shape)
    {
        var before = original.FindSection(name)?.Section;
        var after = form.FindSection(name)?.Section;
        return new JsonObject
        {
            ["section"] = name,
            ["before"] = before is null ? null : Lines(before, shape),
            ["after"] = after is null ? null : Lines(after, shape),
        };
    }

    private static JsonArray Lines(FormSection section, FormShape shape) =>
        JsonProperties.Array(FormMap.Section(section, shape.Required, shape.Language));

    private static JsonObject Position(FormPosition position)
    {
        var json = new JsonObject { ["control"] = position.Control };
        if (position.Tab is not null)
        {
            json["tab"] = position.Tab;
        }

        json["section"] = position.Section;
        json["column"] = position.Column;
        json["row"] = position.Row;
        return json;
    }

    private static IEnumerable<JsonNode> Shifted(string name, FormDocument original, FormDocument form, HashSet<string> placed)
    {
        var before = Positions(original.FindSection(name)?.Section);
        var after = Positions(form.FindSection(name)?.Section);
        return after
            .Where(pair => !placed.Contains(pair.Key) && before.TryGetValue(pair.Key, out var old) && old != pair.Value)
            .Select(pair => (JsonNode)new JsonObject { ["control"] = pair.Key, ["section"] = name, ["from"] = before[pair.Key], ["to"] = pair.Value });
    }
}

/// <summary>The structured layout of a form as JSON.</summary>
/// <param name="Required">The required columns.</param>
/// <param name="Language">The language of labels.</param>
internal sealed record FormShape(IReadOnlySet<string> Required, int Language)
{
    /// <summary>A rendered position as <c>column.row</c>, 1-based.</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The position.</returns>
    public static string Slot(FormCellPlacement placement) =>
        CustomizingSupport.Code(placement.Column + 1) + "." + CustomizingSupport.Code(placement.Line + 1);

    /// <summary>The problems as code and English message.</summary>
    /// <param name="problems">The problems.</param>
    /// <returns>The array.</returns>
    public static JsonArray Problems(IReadOnlyList<D365Error> problems) =>
        new([.. problems.Select(problem => (JsonNode)new JsonObject { ["code"] = problem.ErrorCode, ["message"] = Errors.EnglishMessages.Default.Format(problem) })]);

    /// <summary>Adds the header, the tabs and the footer.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="form">The form.</param>
    public void AddForm(JsonObject payload, FormDocument form)
    {
        if (form.Header is { } header)
        {
            payload["header"] = Cells(header);
        }

        payload["tabs"] = new JsonArray([.. form.Tabs.Select(tab => (JsonNode)Tab(tab))]);
        if (form.Footer is { } footer)
        {
            payload["footer"] = Cells(footer);
        }
    }

    /// <summary>One tab with its column widths and sections.</summary>
    /// <param name="tab">The tab.</param>
    /// <returns>The object.</returns>
    public JsonObject Tab(FormTab tab)
    {
        var json = new JsonObject { ["name"] = tab.Key };
        Optional(json, "label", FormLabels.Pick(tab.Labels, Language));
        Flags(json, ("visible", tab.Visible), ("expanded", tab.Expanded), ("showLabel", tab.ShowLabel));
        json["columns"] = JsonProperties.Array(tab.Columns.Select(column => column.Width));
        json["sections"] = new JsonArray([.. tab.Columns.SelectMany((column, index) => column.Sections.Select(section => (JsonNode)Section(section, index + 1)))]);
        return json;
    }

    private JsonObject Section(FormSection section, int tabColumn)
    {
        var layout = FormLayout.Resolve(section);
        var json = new JsonObject { ["name"] = section.Key };
        Optional(json, "label", FormLabels.Pick(section.Labels, Language));
        json["tabColumn"] = tabColumn;
        Flags(json, ("visible", section.Visible), ("showLabel", section.ShowLabel));
        json["layout"] = layout.Mode == FormSectionMode.Table ? "table" : "columns";
        json["columns"] = layout.ColumnCount;
        json["cells"] = Cells(section);
        return json;
    }

    private JsonArray Cells(FormSection section) =>
        new([.. FormLayout.Resolve(section).Placements.Where(placement => !placement.Cell.IsEmpty).Select(placement => (JsonNode)Cell(placement))]);

    private JsonObject Cell(FormCellPlacement placement)
    {
        var cell = placement.Cell;
        var control = cell.Control;
        var json = new JsonObject { ["control"] = cell.Name, ["kind"] = control?.Kind ?? FormControlKinds.Spacer };
        Optional(json, "field", control?.DataField);
        Optional(json, "label", FormLabels.Pick(cell.Labels, Language));
        Where(json, placement);
        Spans(json, placement);
        Mark(json, "required", control?.DataField is { } bound && Required.Contains(bound));
        Mark(json, "readOnly", control?.Disabled ?? false);
        Flags(json, ("showLabel", cell.ShowLabel));
        return json;
    }

    private static void Optional(JsonObject json, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            json[name] = value;
        }
    }

    // Shown cells have a rendered position; the others say why they are not shown.
    private static void Where(JsonObject json, FormCellPlacement placement)
    {
        if (placement.State == FormCellState.Shown)
        {
            json["column"] = placement.Column + 1;
            json["row"] = placement.Line + 1;
        }
        else
        {
            json["state"] = placement.State == FormCellState.Hidden ? "hidden" : "dropped";
        }
    }

    private static void Spans(JsonObject json, FormCellPlacement placement)
    {
        if (placement.Cell.ColSpan > 1)
        {
            json["colSpan"] = placement.Cell.ColSpan;
        }

        if (placement.State == FormCellState.Shown && placement.LineSpan > 1)
        {
            json["rowSpan"] = placement.LineSpan;
        }
    }

    // Flags that are true by default appear only when false.
    private static void Flags(JsonObject json, params (string Name, bool Value)[] flags)
    {
        foreach (var (name, _) in flags.Where(flag => !flag.Value))
        {
            json[name] = false;
        }
    }

    // Marks that are false by default appear only when true.
    private static void Mark(JsonObject json, string name, bool value)
    {
        if (value)
        {
            json[name] = true;
        }
    }
}
