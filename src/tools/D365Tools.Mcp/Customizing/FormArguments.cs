// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;

namespace D365Tools.Mcp.Customizing;

/// <summary>What reading the operations needs from the environment.</summary>
/// <param name="Table">The form's table.</param>
/// <param name="Columns">The columns of the form's table by logical name.</param>
/// <param name="Languages">The provisioned language codes; empty when no label names languages.</param>
/// <param name="Language">The language a plain text label is written in.</param>
internal sealed record FormInputs(string Table, IReadOnlyDictionary<string, FormColumn> Columns, IReadOnlyList<int> Languages, int Language);

/// <summary>A subgrid of the operations: its view must belong to its table.</summary>
/// <param name="Table">The table of the subgrid.</param>
/// <param name="View">The view id.</param>
internal sealed record FormSubgridView(string Table, Guid View);

/// <summary>
/// Reads the <c>operations</c> argument of <c>update_form</c>: an array of objects, each with <c>op</c> and the
/// fields of that operation. Errors name the operation (<c>operations[2].column</c>).
/// </summary>
internal static class FormArguments
{
    /// <summary>The operations argument.</summary>
    public const string OperationsArgument = "operations";

    private const string LabelField = "label";
    private const int DefaultRecordsPerPage = 4;
    private const int MaxRecordsPerPage = 250;

    private static readonly Dictionary<string, Func<OperationReader, FormOperation>> Readers = new(StringComparer.Ordinal)
    {
        ["addField"] = AddField,
        ["addSubgrid"] = AddSubgrid,
        ["addSpacer"] = reader => new AddSpacerOperation(reader.Placement()),
        ["moveControl"] = reader => new MoveControlOperation(reader.Text("control"), reader.Placement()),
        ["removeControl"] = reader => new RemoveControlOperation(reader.Text("control"), reader.Flag("allowRequired") ?? false),
        ["setControl"] = SetControl,
        ["addSection"] = AddSection,
        ["updateSection"] = UpdateSection,
        ["moveSection"] = MoveSection,
        ["removeSection"] = reader => new RemoveSectionOperation(reader.Text("section"), reader.Flag("allowRequired") ?? false),
        ["addTab"] = AddTab,
        ["updateTab"] = UpdateTab,
        ["moveTab"] = reader => new MoveTabOperation(reader.Text("tab")) { Before = reader.OptionalText("before"), After = reader.OptionalText("after") },
        ["removeTab"] = reader => new RemoveTabOperation(reader.Text("tab"), reader.Flag("allowRequired") ?? false),
    };

    /// <summary>Returns whether a label of the operations names languages, so the provisioned languages are needed.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns><see langword="true"/> when a label is an object.</returns>
    public static bool NamesLanguages(ToolArguments arguments) =>
        arguments.OptionalObjects(OperationsArgument).Any(item => JsonProperties.Optional(item, LabelField) is { ValueKind: JsonValueKind.Object });

    /// <summary>Reads the operations.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="inputs">The columns and languages.</param>
    /// <returns>The operations in order, and the subgrid views to check.</returns>
    /// <exception cref="D365Exception">An operation is malformed or names an unusable column.</exception>
    public static (IReadOnlyList<FormOperation> Operations, IReadOnlyList<FormSubgridView> Views) Read(ToolArguments arguments, FormInputs inputs)
    {
        var items = arguments.OptionalObjects(OperationsArgument);
        if (items.Count == 0)
        {
            throw ToolArguments.Missing(OperationsArgument);
        }

        var views = new List<FormSubgridView>();
        var operations = items.Select((item, index) => new OperationReader(item, OperationsArgument + "[" + CustomizingSupport.Code(index) + "]", inputs, views).Read()).ToList();
        return (operations, views);
    }

    private static AddFieldOperation AddField(OperationReader reader)
    {
        var name = reader.Text("column");
        var column = reader.Inputs.Columns.TryGetValue(name, out var found)
            ? found
            : throw new D365Exception(CustomizingErrorKeys.FormColumnUnknown, new TranslationArgument("table", reader.Inputs.Table), new TranslationArgument("column", name));
        var classId = column.ValidForForm ? FormControlClasses.For(column) : null;
        if (classId is null)
        {
            throw new D365Exception(CustomizingErrorKeys.FormColumnNotForForm, new TranslationArgument("column", column.Name), new TranslationArgument("type", column.Type));
        }

        return new AddFieldOperation(column.Name, classId, reader.Labels() ?? column.Labels, reader.Placement());
    }

    private static AddSubgridOperation AddSubgrid(OperationReader reader)
    {
        var id = reader.Text("id");
        var table = reader.Text("table");
        var view = reader.Guid("view");
        reader.Views.Add(new FormSubgridView(table, view));
        var rows = reader.Int("recordsPerPage") ?? DefaultRecordsPerPage;
        return rows is > 0 and <= MaxRecordsPerPage
            ? new AddSubgridOperation(id, table, view, reader.OptionalText("relationship"), rows, reader.Labels() ?? reader.Default(id), reader.Placement())
            : throw reader.Invalid("recordsPerPage");
    }

    private static SetControlOperation SetControl(OperationReader reader) => new(reader.Text("control"))
    {
        Texts = reader.Labels(),
        ShowLabel = reader.Flag("showLabel"),
        Visible = reader.Flag("visible"),
        Disabled = reader.Flag("readOnly"),
        ColSpan = reader.Int("colSpan"),
        RowSpan = reader.Int("rowSpan"),
    };

    private static AddSectionOperation AddSection(OperationReader reader)
    {
        var name = reader.Text("name");
        return new AddSectionOperation(name, reader.Text("tab"), reader.Labels() ?? reader.Default(name), reader.Int("columns") ?? 1)
        {
            TabColumn = reader.Int("tabColumn"),
            Before = reader.OptionalText("before"),
            After = reader.OptionalText("after"),
            ShowLabel = reader.Flag("showLabel") ?? true,
        };
    }

    private static UpdateSectionOperation UpdateSection(OperationReader reader) => new(reader.Text("section"))
    {
        Texts = reader.Labels(),
        ShowLabel = reader.Flag("showLabel"),
        Visible = reader.Flag("visible"),
        Columns = reader.Int("columns"),
    };

    private static MoveSectionOperation MoveSection(OperationReader reader) => new(reader.Text("section"), reader.OptionalText("tab"))
    {
        TabColumn = reader.Int("tabColumn"),
        Before = reader.OptionalText("before"),
        After = reader.OptionalText("after"),
    };

    private static AddTabOperation AddTab(OperationReader reader)
    {
        var name = reader.Text("name");
        return new AddTabOperation(name, reader.Labels() ?? reader.Default(name), reader.Ints("widths") ?? [100])
        {
            Before = reader.OptionalText("before"),
            After = reader.OptionalText("after"),
        };
    }

    private static UpdateTabOperation UpdateTab(OperationReader reader) => new(reader.Text("tab"))
    {
        Texts = reader.Labels(),
        Visible = reader.Flag("visible"),
        Expanded = reader.Flag("expanded"),
        ShowLabel = reader.Flag("showLabel"),
    };

    /// <summary>Reads the fields of one operation; errors name the field within the operation.</summary>
    private sealed class OperationReader(JsonElement item, string path, FormInputs inputs, List<FormSubgridView> views)
    {
        public FormInputs Inputs { get; } = inputs;

        public List<FormSubgridView> Views { get; } = views;

        public FormOperation Read()
        {
            var op = Text("op");
            return Readers.TryGetValue(op, out var read) ? read(this) : throw Invalid("op");
        }

        public D365Exception Invalid(string field) => ToolArguments.Invalid(path + "." + field);

        public string Text(string field) => OptionalText(field) ?? throw ToolArguments.Missing(path + "." + field);

        public string? OptionalText(string field) => Value(field) switch
        {
            null => null,
            { ValueKind: JsonValueKind.String } value when !string.IsNullOrWhiteSpace(value.GetString()) => value.GetString()!.Trim(),
            _ => throw Invalid(field),
        };

        public Guid Guid(string field) => System.Guid.TryParse(Text(field), out var id) ? id : throw Invalid(field);

        public bool? Flag(string field) => Value(field) switch
        {
            null => null,
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            _ => throw Invalid(field),
        };

        public int? Int(string field) => Value(field) switch
        {
            null => null,
            { ValueKind: JsonValueKind.Number } value when value.TryGetInt32(out var number) => number,
            _ => throw Invalid(field),
        };

        public IReadOnlyList<int>? Ints(string field) => Value(field) switch
        {
            null => null,
            { ValueKind: JsonValueKind.Array } value => [.. value.EnumerateArray().Select(entry => entry.ValueKind == JsonValueKind.Number && entry.TryGetInt32(out var number) ? number : throw Invalid(field))],
            _ => throw Invalid(field),
        };

        // Exactly one of before, after and at.
        public FormPlacement Placement()
        {
            var before = OptionalText("before");
            var after = OptionalText("after");
            var at = Value("at");
            if ((before is null ? 0 : 1) + (after is null ? 0 : 1) + (at is null ? 0 : 1) > 1)
            {
                throw Invalid("at");
            }

            return at is { } position ? Position(position) : new FormPlacement { Before = before, After = after };
        }

        /// <summary>A label: one text in the form's language, or texts by provisioned language code.</summary>
        public SortedDictionary<int, string>? Labels() => Value(LabelField) switch
        {
            null => null,
            { ValueKind: JsonValueKind.String } => Default(Text(LabelField)),
            { ValueKind: JsonValueKind.Object } value => Texts(value),
            _ => throw Invalid(LabelField),
        };

        public SortedDictionary<int, string> Default(string text) => new SortedDictionary<int, string> { [Inputs.Language] = text };

        private FormPlacement Position(JsonElement position)
        {
            var reader = position.ValueKind == JsonValueKind.Object ? new OperationReader(position, path + ".at", Inputs, Views) : throw Invalid("at");
            return new FormPlacement { Section = reader.Text("section"), Column = reader.Int("column"), Row = reader.Int("row") };
        }

        private SortedDictionary<int, string> Texts(JsonElement value)
        {
            var texts = new SortedDictionary<int, string>();
            foreach (var property in value.EnumerateObject())
            {
                var text = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : string.Empty;
                texts[Language(property.Name)] = string.IsNullOrWhiteSpace(text) ? throw Invalid(LabelField) : text;
            }

            return texts.Count > 0 ? texts : throw Invalid(LabelField);
        }

        private int Language(string name)
        {
            var languages = Inputs.Languages;
            if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var language))
            {
                throw Invalid(LabelField);
            }

            return languages.Contains(language)
                ? language
                : throw new D365Exception(
                    McpErrorKeys.CustomizingLanguageNotProvisioned,
                    new TranslationArgument("language", language),
                    new TranslationArgument("languages", string.Join(", ", languages.Select(CustomizingSupport.Code))));
        }

        private JsonElement? Value(string field) =>
            item.TryGetProperty(field, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;
    }
}
