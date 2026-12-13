// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;

namespace D365Tools.Solutions.Customizing;

/// <summary>The kinds of controls a form cell can hold.</summary>
public static class FormControlKinds
{
    /// <summary>A control bound to a column.</summary>
    public const string Field = "field";

    /// <summary>A spacer.</summary>
    public const string Spacer = "spacer";

    /// <summary>A subgrid of related or other records.</summary>
    public const string Subgrid = "subgrid";

    /// <summary>A web resource.</summary>
    public const string WebResource = "webResource";

    /// <summary>A quick view form of a related record.</summary>
    public const string QuickView = "quickView";

    /// <summary>An iframe.</summary>
    public const string IFrame = "iframe";

    /// <summary>The timeline (notes) control.</summary>
    public const string Notes = "notes";

    /// <summary>Any other unbound control.</summary>
    public const string Other = "other";
}

/// <summary>Reads and writes the <c>labels</c> element of form XML elements.</summary>
public static class FormLabels
{
    /// <summary>Reads the labels below an element, by language code.</summary>
    /// <param name="element">The tab, section or cell.</param>
    /// <returns>The texts by language code.</returns>
    public static SortedDictionary<int, string> Read(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var texts = new SortedDictionary<int, string>();
        foreach (var label in element.Element("labels")?.Elements("label") ?? [])
        {
            if (int.TryParse((string?)label.Attribute("languagecode"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var language))
            {
                texts[language] = (string?)label.Attribute("description") ?? string.Empty;
            }
        }

        return texts;
    }

    /// <summary>Lays texts over the labels of an element; other languages keep their text.</summary>
    /// <param name="element">The tab, section or cell.</param>
    /// <param name="texts">The new texts by language code.</param>
    public static void Write(XElement element, IReadOnlyDictionary<int, string> texts)
    {
        // Stryker disable once Statement : reading the labels rejects null the same way.
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(texts);
        var merged = Read(element);
        foreach (var (language, text) in texts)
        {
            merged[language] = text;
        }

        var labels = element.Element("labels");
        if (labels is null)
        {
            labels = new XElement("labels");
            element.AddFirst(labels);
        }

        labels.ReplaceNodes(merged.Select(pair => new XElement(
            "label",
            new XAttribute("description", pair.Value),
            new XAttribute("languagecode", pair.Key.ToString(CultureInfo.InvariantCulture)))));
    }

    /// <summary>The text in a language, else the first text in the order of the language codes.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="language">The preferred language code.</param>
    /// <returns>The text, or an empty string.</returns>
    public static string Pick(IReadOnlyDictionary<int, string> texts, int language)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return texts.TryGetValue(language, out var text) ? text : texts.Values.FirstOrDefault() ?? string.Empty;
    }
}

/// <summary>A control in a form cell.</summary>
/// <param name="Element">The <c>control</c> element.</param>
public sealed record FormControl(XElement Element)
{
    /// <summary>Gets the control id, the name that client scripts and the rendered page use.</summary>
    public string Id => (string?)Element.Attribute("id") ?? string.Empty;

    /// <summary>Gets the class id (the control type), upper case with braces.</summary>
    public string ClassId => ((string?)Element.Attribute("classid") ?? string.Empty).ToUpperInvariant();

    /// <summary>Gets the bound column, if any.</summary>
    public string? DataField => (string?)Element.Attribute("datafieldname");

    /// <summary>Gets a value indicating whether the control is read-only.</summary>
    public bool Disabled => FormXml.Flag(Element, "disabled", false);

    /// <summary>Gets the unique id of the control, if any.</summary>
    public string? UniqueId => (string?)Element.Attribute("uniqueid");

    /// <summary>Gets the kind of control.</summary>
    public string Kind => FormControlClasses.Kind(ClassId, DataField);

    /// <summary>Gets a named parameter of the control (for example <c>TargetEntityType</c> of a subgrid).</summary>
    /// <param name="name">The parameter element name.</param>
    /// <returns>The value, or null.</returns>
    public string? Parameter(string name) => (string?)Element.Element("parameters")?.Element(name);
}

/// <summary>A cell of a section, header or footer.</summary>
/// <param name="Element">The <c>cell</c> element.</param>
public sealed record FormCell(XElement Element)
{
    /// <summary>Gets the cell id.</summary>
    public string Id => (string?)Element.Attribute("id") ?? string.Empty;

    /// <summary>Gets the number of columns the cell spans (at least 1).</summary>
    public int ColSpan => FormXml.Span(Element, "colspan");

    /// <summary>Gets the number of rows the cell spans (at least 1).</summary>
    public int RowSpan => FormXml.Span(Element, "rowspan");

    /// <summary>Gets a value indicating whether the cell is visible.</summary>
    public bool Visible => FormXml.Flag(Element, "visible", true);

    /// <summary>Gets a value indicating whether the label is shown.</summary>
    public bool ShowLabel => FormXml.Flag(Element, "showlabel", true);

    /// <summary>Gets the labels by language code.</summary>
    public SortedDictionary<int, string> Labels => FormLabels.Read(Element);

    /// <summary>Gets the control, or null for an empty cell.</summary>
    public FormControl? Control => Element.Element("control") is { } control ? new FormControl(control) : null;

    /// <summary>Gets a value indicating whether the cell is a spacer.</summary>
    public bool IsSpacer => FormXml.Flag(Element, "userspacer", false) || Control?.Kind == FormControlKinds.Spacer;

    /// <summary>Gets a value indicating whether the cell is empty: no control and not a spacer.</summary>
    public bool IsEmpty => Control is null && !IsSpacer;

    /// <summary>Gets the name the layout map and the anchors use: the control id, or <c>(spacer)</c> and <c>(empty)</c>.</summary>
    public string Name => Control?.Id is { Length: > 0 } id ? id : IsSpacer ? "(spacer)" : "(empty)";
}

/// <summary>A row of cells.</summary>
/// <param name="Element">The <c>row</c> element.</param>
public sealed record FormRow(XElement Element)
{
    /// <summary>Gets the cells in document order.</summary>
    public IReadOnlyList<FormCell> Cells => [.. Element.Elements("cell").Select(cell => new FormCell(cell))];
}

/// <summary>A section, or the header or footer, which have rows and cells like a section.</summary>
/// <param name="Element">The <c>section</c>, <c>header</c> or <c>footer</c> element.</param>
public sealed record FormSection(XElement Element)
{
    /// <summary>Gets the section id.</summary>
    public string Id => (string?)Element.Attribute("id") ?? string.Empty;

    /// <summary>Gets the section name (the header and footer use their element name).</summary>
    public string Name => IsSection ? (string?)Element.Attribute("name") ?? string.Empty : Element.Name.LocalName;

    /// <summary>Gets the name, or the id of a section without a name: how the tools refer to it.</summary>
    public string Key => Name.Length > 0 ? Name : Id;

    /// <summary>Gets a value indicating whether this is a section of a tab (not the header or footer).</summary>
    public bool IsSection => Element.Name.LocalName == "section";

    /// <summary>Gets the labels by language code.</summary>
    public SortedDictionary<int, string> Labels => FormLabels.Read(Element);

    /// <summary>Gets a value indicating whether the section is visible.</summary>
    public bool Visible => FormXml.Flag(Element, "visible", true);

    /// <summary>Gets a value indicating whether the section label is shown.</summary>
    public bool ShowLabel => FormXml.Flag(Element, "showlabel", true);

    /// <summary>Gets the declared columns attribute (<c>1</c>, <c>2</c>, <c>111</c> ...), as written.</summary>
    public string DeclaredColumns => (string?)Element.Attribute("columns") ?? "1";

    /// <summary>Gets the position of the cell labels (<c>Left</c> or <c>Top</c>), if set.</summary>
    public string? LabelPosition => (string?)Element.Attribute("celllabelposition");

    /// <summary>Gets the rows in document order.</summary>
    public IReadOnlyList<FormRow> Rows => [.. (Element.Element("rows")?.Elements("row") ?? []).Select(row => new FormRow(row))];

    /// <summary>Gets every cell in document order.</summary>
    public IEnumerable<FormCell> Cells => Rows.SelectMany(row => row.Cells);
}

/// <summary>A column of a tab.</summary>
/// <param name="Element">The <c>column</c> element.</param>
public sealed record FormTabColumn(XElement Element)
{
    /// <summary>Gets the width as written (for example <c>50%</c>).</summary>
    public string Width => (string?)Element.Attribute("width") ?? "100%";

    /// <summary>Gets the sections from top to bottom.</summary>
    public IReadOnlyList<FormSection> Sections => [.. (Element.Element("sections")?.Elements("section") ?? []).Select(section => new FormSection(section))];
}

/// <summary>A tab.</summary>
/// <param name="Element">The <c>tab</c> element.</param>
public sealed record FormTab(XElement Element)
{
    /// <summary>Gets the tab id.</summary>
    public string Id => (string?)Element.Attribute("id") ?? string.Empty;

    /// <summary>Gets the tab name.</summary>
    public string Name => (string?)Element.Attribute("name") ?? string.Empty;

    /// <summary>Gets the name, or the id of a tab without a name: how the tools refer to it.</summary>
    public string Key => Name.Length > 0 ? Name : Id;

    /// <summary>Gets the labels by language code.</summary>
    public SortedDictionary<int, string> Labels => FormLabels.Read(Element);

    /// <summary>Gets a value indicating whether the tab is visible.</summary>
    public bool Visible => FormXml.Flag(Element, "visible", true);

    /// <summary>Gets a value indicating whether the tab is expanded.</summary>
    public bool Expanded => FormXml.Flag(Element, "expanded", true);

    /// <summary>Gets a value indicating whether the tab label is shown.</summary>
    public bool ShowLabel => FormXml.Flag(Element, "showlabel", true);

    /// <summary>Gets the columns from left to right.</summary>
    public IReadOnlyList<FormTabColumn> Columns => [.. (Element.Element("columns")?.Elements("column") ?? []).Select(column => new FormTabColumn(column))];

    /// <summary>Gets every section of the tab, column by column.</summary>
    public IEnumerable<FormSection> Sections => Columns.SelectMany(column => column.Sections);
}

/// <summary>Where a cell is: its section and, for sections of tabs, the tab.</summary>
/// <param name="Cell">The cell.</param>
/// <param name="Section">The section, header or footer.</param>
/// <param name="Tab">The tab, or null in the header and footer.</param>
public sealed record FormCellLocation(FormCell Cell, FormSection Section, FormTab? Tab);

/// <summary>
/// A form definition (<c>FormXml</c> of a <c>systemform</c>) as a view over its XML. The XML is kept as is, so
/// events, libraries, navigation and every attribute the model does not know survive a change.
/// </summary>
public sealed class FormDocument
{
    private FormDocument(XElement root)
    {
        Root = root;
    }

    /// <summary>Gets the <c>form</c> element.</summary>
    public XElement Root { get; }

    /// <summary>Gets the tabs in order.</summary>
    public IReadOnlyList<FormTab> Tabs => [.. (Root.Element("tabs")?.Elements("tab") ?? []).Select(tab => new FormTab(tab))];

    /// <summary>Gets the header, if any.</summary>
    public FormSection? Header => Root.Element("header") is { } header ? new FormSection(header) : null;

    /// <summary>Gets the footer, if any.</summary>
    public FormSection? Footer => Root.Element("footer") is { } footer ? new FormSection(footer) : null;

    /// <summary>Gets the form XML without formatting.</summary>
    public string Xml => Root.ToString(SaveOptions.DisableFormatting);

    /// <summary>Gets the first language code of any label, used for the empty labels of new cells (1033 when there is none).</summary>
    public int FirstLanguage =>
        Root.Descendants("label").Select(label => FormXml.Int((string?)label.Attribute("languagecode"))).FirstOrDefault(code => code > 0) is var code and > 0 ? code : 1033;

    /// <summary>Parses form XML without DTD processing.</summary>
    /// <param name="xml">The XML; the root is <c>form</c>, or <c>systemform</c>/<c>forms</c> wrapping it as in an unpacked solution.</param>
    /// <returns>The form.</returns>
    /// <exception cref="D365Exception">The XML is not well-formed or has no <c>form</c> element.</exception>
    public static FormDocument Parse(string xml)
    {
        var root = RibbonDiff.Load(xml, CustomizingErrorKeys.FormXmlInvalid);
        var form = root.Name.LocalName == "form" ? root : root.Descendants("form").FirstOrDefault();
        return form is not null ? new FormDocument(form) : throw new D365Exception(CustomizingErrorKeys.FormRootInvalid, new Runtime.I18n.TranslationArgument("element", root.Name.LocalName));
    }

    /// <summary>Every section with cells: header, the sections of all tabs, footer.</summary>
    /// <returns>The sections with their tabs.</returns>
    public IEnumerable<(FormSection Section, FormTab? Tab)> Grids()
    {
        if (Header is { } header)
        {
            yield return (header, null);
        }

        foreach (var tab in Tabs)
        {
            foreach (var section in tab.Sections)
            {
                yield return (section, tab);
            }
        }

        if (Footer is { } footer)
        {
            yield return (footer, null);
        }
    }

    /// <summary>Every cell with its location.</summary>
    /// <returns>The cells.</returns>
    public IEnumerable<FormCellLocation> Cells() =>
        Grids().SelectMany(grid => grid.Section.Cells.Select(cell => new FormCellLocation(cell, grid.Section, grid.Tab)));

    /// <summary>Finds the cell of a control by control id, or by bound column when exactly one control is bound to it.</summary>
    /// <param name="name">The control id or column.</param>
    /// <returns>The location, or null.</returns>
    public FormCellLocation? FindControl(string name)
    {
        var cells = Cells().Where(location => location.Cell.Control is not null).ToList();
        var byId = cells.FirstOrDefault(location => string.Equals(location.Cell.Control!.Id, name, StringComparison.OrdinalIgnoreCase));
        var byField = cells.Where(location => string.Equals(location.Cell.Control!.DataField, name, StringComparison.OrdinalIgnoreCase)).ToList();
        return byId ?? (byField.Count == 1 ? byField[0] : null);
    }

    /// <summary>Finds a section by name or id, or the header or footer by their element name.</summary>
    /// <param name="name">The name or id.</param>
    /// <returns>The section with its tab, or null.</returns>
    public (FormSection Section, FormTab? Tab)? FindSection(string name) =>
        Grids().Where(grid => Matches(grid.Section.Name, grid.Section.Id, name)).Select(grid => ((FormSection, FormTab?)?)grid).FirstOrDefault();

    /// <summary>Finds a tab by name or id.</summary>
    /// <param name="name">The name or id.</param>
    /// <returns>The tab, or null.</returns>
    public FormTab? FindTab(string name) => Tabs.FirstOrDefault(tab => Matches(tab.Name, tab.Id, name));

    /// <summary>Compares a name or id with what the caller gave; ids match with or without braces.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="id">The element id.</param>
    /// <param name="given">The given name or id.</param>
    /// <returns>Whether they match.</returns>
    internal static bool Matches(string name, string id, string given) =>
        (name.Length > 0 && string.Equals(name, given, StringComparison.OrdinalIgnoreCase))
        || (Guid.TryParse(given, out var wanted) && Guid.TryParse(id, out var actual) && wanted == actual);
}

/// <summary>Small helpers for form XML attributes.</summary>
internal static class FormXml
{
    /// <summary>Reads a boolean attribute (<c>true</c>, <c>false</c>, <c>1</c>, <c>0</c>).</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fallback">The value when the attribute is absent or unreadable.</param>
    /// <returns>The value.</returns>
    public static bool Flag(XElement element, string name, bool fallback) => ((string?)element.Attribute(name))?.ToLowerInvariant() switch
    {
        "true" or "1" => true,
        "false" or "0" => false,
        _ => fallback,
    };

    /// <summary>Reads a span attribute; missing or invalid values are 1.</summary>
    /// <param name="element">The cell.</param>
    /// <param name="name"><c>colspan</c> or <c>rowspan</c>.</param>
    /// <returns>The span.</returns>
    public static int Span(XElement element, string name) => Math.Max(1, Int((string?)element.Attribute(name)));

    /// <summary>Reads an integer; invalid values are 0.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The value.</returns>
    public static int Int(string? text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

}
