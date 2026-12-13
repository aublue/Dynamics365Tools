// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>One change of a form layout.</summary>
public abstract record FormOperation
{
    /// <summary>Gets the operation name as the tools spell it.</summary>
    public abstract string Name { get; }

    /// <summary>Applies the change.</summary>
    /// <param name="session">The edit.</param>
    public abstract void Apply(FormEditSession session);

    /// <summary>Checks a name for new tabs, sections and controls.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name.</returns>
    protected static string ValidName(string name) =>
        Regex.IsMatch(name, "^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.None, TimeSpan.FromSeconds(1))
            ? name
            : throw new D365Exception(CustomizingErrorKeys.FormNameInvalid, new TranslationArgument("name", name));

    /// <summary>An empty <c>labels</c> element filled with texts.</summary>
    /// <param name="texts">The texts by language code.</param>
    /// <returns>The element.</returns>
    protected static XElement Labels(IReadOnlyDictionary<int, string> texts) =>
        new("labels", texts.OrderBy(pair => pair.Key).Select(pair => new XElement(
            "label", new XAttribute("description", pair.Value), new XAttribute("languagecode", pair.Key.ToString(CultureInfo.InvariantCulture)))));

    /// <summary>A control id that is not used yet: the wanted id, or the id with a number appended.</summary>
    /// <param name="form">The form.</param>
    /// <param name="wanted">The wanted id.</param>
    /// <returns>The id.</returns>
    protected static string FreeControlId(FormDocument form, string wanted) => FreeControlId(form, wanted, wanted, 1);

    /// <summary>A control id not used on the form: the prefix with the first free number from 1.</summary>
    /// <param name="form">The form.</param>
    /// <param name="prefix">The prefix.</param>
    /// <returns>The id.</returns>
    protected static string NumberedControlId(FormDocument form, string prefix) => FreeControlId(form, prefix + "1", prefix, 2);

    private static string FreeControlId(FormDocument form, string wanted, string prefix, int first)
    {
        var used = new HashSet<string>(form.Root.Descendants("control").Select(control => (string?)control.Attribute("id")).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        var id = wanted;
        for (var number = first; used.Contains(id); number++)
        {
            id = prefix + number.ToString(CultureInfo.InvariantCulture);
        }

        return id;
    }

    /// <summary>Sets a boolean attribute when a value is given.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="value">The value, or null to keep it.</param>
    protected static void SetFlag(XElement element, string name, bool? value)
    {
        if (value is { } flag)
        {
            element.SetAttributeValue(name, flag ? "true" : "false");
        }
    }
}

/// <summary>Adds a control bound to a column.</summary>
/// <param name="Column">The column, checked against the metadata by the caller.</param>
/// <param name="ClassId">The control class id.</param>
/// <param name="Texts">The cell label by language code (the column's display names when not given).</param>
/// <param name="Placement">Where it goes.</param>
public sealed record AddFieldOperation(string Column, string ClassId, IReadOnlyDictionary<int, string> Texts, FormPlacement Placement) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "addField";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var cell = new XElement(
            "cell",
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("showlabel", "true"),
            Labels(Texts),
            new XElement(
                "control",
                new XAttribute("id", FreeControlId(session.Form, Column)),
                new XAttribute("classid", ClassId),
                new XAttribute("datafieldname", Column),
                new XAttribute("disabled", "false"),
                new XAttribute("uniqueid", session.Options.NewId())));
        session.Put(cell, Placement, Name);
    }
}

/// <summary>Adds a subgrid.</summary>
/// <param name="Id">The control id.</param>
/// <param name="Table">The table of the listed records.</param>
/// <param name="View">The default view of the subgrid.</param>
/// <param name="Relationship">The relationship that limits the records to related ones, or null for all records.</param>
/// <param name="RecordsPerPage">The number of rows per page.</param>
/// <param name="Texts">The label by language code.</param>
/// <param name="Placement">Where it goes.</param>
public sealed record AddSubgridOperation(string Id, string Table, Guid View, string? Relationship, int RecordsPerPage, IReadOnlyDictionary<int, string> Texts, FormPlacement Placement) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "addSubgrid";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var id = ValidName(Id);
        if (session.Form.FindControl(id) is not null)
        {
            throw new D365Exception(CustomizingErrorKeys.FormDuplicateId, new TranslationArgument("kind", "control id"), new TranslationArgument("id", id));
        }

        var parameters = new XElement(
            "parameters",
            new XElement("ViewId", "{" + View.ToString().ToUpperInvariant() + "}"),
            new XElement("IsUserView", "false"),
            new XElement("RelationshipName", Relationship ?? string.Empty),
            new XElement("TargetEntityType", Table),
            new XElement("AutoExpand", "Fixed"),
            new XElement("EnableQuickFind", "false"),
            new XElement("EnableViewPicker", "false"),
            new XElement("ViewIds", string.Empty),
            new XElement("EnableJumpBar", "false"),
            new XElement("ChartGridMode", "Grid"),
            new XElement("VisualizationId", string.Empty),
            new XElement("IsUserChart", "false"),
            new XElement("EnableChartPicker", "false"),
            new XElement("RecordsPerPage", RecordsPerPage.ToString(CultureInfo.InvariantCulture)));
        var cell = new XElement(
            "cell",
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("showlabel", "true"),
            new XAttribute("auto", "false"),
            Labels(Texts),
            new XElement(
                "control",
                new XAttribute("indicationOfSubgrid", "true"),
                new XAttribute("id", id),
                new XAttribute("classid", FormControlClasses.Subgrid),
                new XAttribute("uniqueid", session.Options.NewId()),
                parameters));
        session.Put(cell, Placement, Name);
    }
}

/// <summary>Adds a spacer: an empty cell that takes the space of one field.</summary>
/// <param name="Placement">Where it goes.</param>
public sealed record AddSpacerOperation(FormPlacement Placement) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "addSpacer";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var cell = new XElement(
            "cell",
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("showlabel", "false"),
            new XAttribute("userspacer", "true"),
            Labels(new Dictionary<int, string> { [session.Form.FirstLanguage] = string.Empty }),
            new XElement("control", new XAttribute("id", NumberedControlId(session.Form, "spacer_")), new XAttribute("classid", FormControlClasses.Spacer)));
        session.Put(cell, Placement, Name);
    }
}

/// <summary>Moves a control (with its cell, label and settings) to another place.</summary>
/// <param name="Control">The control id or bound column.</param>
/// <param name="Placement">Where it goes.</param>
public sealed record MoveControlOperation(string Control, FormPlacement Placement) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "moveControl";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var location = session.Control(Control);
        if ((Placement.Before ?? Placement.After) is { } anchor && session.Form.FindControl(anchor)?.Cell.Element == location.Cell.Element)
        {
            throw new D365Exception(CustomizingErrorKeys.FormPlacementMissing, new TranslationArgument("operation", Name));
        }

        var cell = session.Take(location);
        cell.SetAttributeValue("colspan", null);
        cell.SetAttributeValue("rowspan", null);
        session.Put(cell, Placement, Name);
    }
}

/// <summary>Removes a control and its cell.</summary>
/// <param name="Control">The control id or bound column.</param>
/// <param name="AllowRequired">Whether the last control of a required column may go.</param>
public sealed record RemoveControlOperation(string Control, bool AllowRequired) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "removeControl";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var location = session.Control(Control);
        if (AllowRequired && location.Cell.Control?.DataField is { } field)
        {
            session.AllowedRequired.Add(field);
        }

        session.Take(location);
    }
}

/// <summary>Changes the label, visibility, read-only state or spans of a control's cell.</summary>
/// <param name="Control">The control id or bound column.</param>
public sealed record SetControlOperation(string Control) : FormOperation
{
    /// <summary>Gets the new label texts by language code.</summary>
    public IReadOnlyDictionary<int, string>? Texts { get; init; }

    /// <summary>Gets whether the label is shown.</summary>
    public bool? ShowLabel { get; init; }

    /// <summary>Gets whether the cell is visible.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets whether the control is read-only.</summary>
    public bool? Disabled { get; init; }

    /// <summary>Gets the new column span.</summary>
    public int? ColSpan { get; init; }

    /// <summary>Gets the new row span.</summary>
    public int? RowSpan { get; init; }

    /// <inheritdoc/>
    public override string Name => "setControl";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var location = session.Control(Control);
        var cell = location.Cell.Element;
        session.Changed(location.Section);
        if (Texts is not null)
        {
            FormLabels.Write(cell, Texts);
        }

        SetFlag(cell, "showlabel", ShowLabel);
        SetFlag(cell.Element("control")!, "disabled", Disabled);
        if (ColSpan is not null || RowSpan is not null)
        {
            Resize(session, location);
        }

        SetFlag(cell, "visible", Visible);
    }

    // Spans change on the grid, so that the cell keeps its slot and needs free slots to grow into.
    private void Resize(FormEditSession session, FormCellLocation location)
    {
        var grid = session.Grid(location.Section);
        var item = grid.Find(location.Cell.Element);
        var (colSpan, rowSpan) = (Math.Max(1, ColSpan ?? location.Cell.ColSpan), Math.Max(1, RowSpan ?? location.Cell.RowSpan));
        if (item is not null)
        {
            grid.Items.Remove(item);
            if (!grid.IsFree(item.Row, item.Column, rowSpan, colSpan))
            {
                throw new D365Exception(
                    CustomizingErrorKeys.FormSlotOccupied,
                    new TranslationArgument("control", location.Cell.Name),
                    new TranslationArgument("colspan", colSpan),
                    new TranslationArgument("rowspan", rowSpan));
            }

            (item.ColSpan, item.RowSpan) = (colSpan, rowSpan);
            grid.Place(item, item.Row, item.Column);
            grid.Write();
            return;
        }

        location.Cell.Element.SetAttributeValue("colspan", colSpan.ToString(CultureInfo.InvariantCulture));
        location.Cell.Element.SetAttributeValue("rowspan", rowSpan.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Adds a section to a tab column.</summary>
/// <param name="Section">The section name.</param>
/// <param name="Tab">The tab.</param>
/// <param name="Texts">The label by language code.</param>
/// <param name="Columns">The number of columns (1 to 4).</param>
public sealed record AddSectionOperation(string Section, string Tab, IReadOnlyDictionary<int, string> Texts, int Columns) : FormOperation
{
    /// <summary>Gets the tab column (1-based); the first column when not given.</summary>
    public int? TabColumn { get; init; }

    /// <summary>Gets the section the new one goes above.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the section the new one goes below.</summary>
    public string? After { get; init; }

    /// <summary>Gets whether the label is shown.</summary>
    public bool ShowLabel { get; init; } = true;

    /// <inheritdoc/>
    public override string Name => "addSection";

    /// <summary>Creates a section element with one row of empty cells.</summary>
    /// <param name="session">The edit.</param>
    /// <param name="name">The section name.</param>
    /// <param name="texts">The label.</param>
    /// <param name="columns">The number of columns.</param>
    /// <param name="showLabel">Whether the label is shown.</param>
    /// <returns>The element.</returns>
    internal static XElement Create(FormEditSession session, string name, IReadOnlyDictionary<int, string> texts, int columns, bool showLabel)
    {

        var cells = Enumerable.Range(0, SectionColumns.Check(columns)).Select(_ => new XElement(
            "cell",
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("showlabel", "false"),
            Labels(new Dictionary<int, string> { [session.Form.FirstLanguage] = string.Empty })));
        return new XElement(
            "section",
            new XAttribute("name", ValidName(name)),
            new XAttribute("showlabel", showLabel ? "true" : "false"),
            new XAttribute("showbar", "false"),
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("IsUserDefined", "0"),
            new XAttribute("columns", columns.ToString(CultureInfo.InvariantCulture)),
            Labels(texts),
            new XElement("rows", new XElement("row", cells)));
    }

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var section = Create(session, Section, Texts, Columns, ShowLabel);
        SectionPlacer.Put(session, section, Tab, TabColumn, Before, After);
        session.Changed(new FormSection(section));
    }
}

/// <summary>Changes a section: label, visibility and the number of columns (the cells flow into the new columns).</summary>
/// <param name="Section">The section name or id.</param>
public sealed record UpdateSectionOperation(string Section) : FormOperation
{
    /// <summary>Gets the new label texts by language code.</summary>
    public IReadOnlyDictionary<int, string>? Texts { get; init; }

    /// <summary>Gets whether the label is shown.</summary>
    public bool? ShowLabel { get; init; }

    /// <summary>Gets whether the section is visible.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the new number of columns.</summary>
    public int? Columns { get; init; }

    /// <inheritdoc/>
    public override string Name => "updateSection";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (section, _) = session.Section(Section);
        session.Changed(section);
        if (Texts is not null)
        {
            FormLabels.Write(section.Element, Texts);
        }

        SetFlag(section.Element, "showlabel", ShowLabel);
        SetFlag(section.Element, "visible", Visible);
        if (Columns is { } columns)
        {
            var grid = session.Grid(section);
            grid.Reflow(SectionColumns.Check(columns));
            grid.Write();
            section.Element.SetAttributeValue("columns", columns.ToString(CultureInfo.InvariantCulture));
        }
    }
}

/// <summary>Moves a section to another place in its tab or to another tab.</summary>
/// <param name="Section">The section name or id.</param>
/// <param name="Tab">The target tab; the section's tab when null.</param>
public sealed record MoveSectionOperation(string Section, string? Tab) : FormOperation
{
    /// <summary>Gets the tab column (1-based).</summary>
    public int? TabColumn { get; init; }

    /// <summary>Gets the section the moved one goes above.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the section the moved one goes below.</summary>
    public string? After { get; init; }

    /// <inheritdoc/>
    public override string Name => "moveSection";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (section, tab) = session.Section(Section);
        var target = Tab ?? tab?.Key ?? throw new D365Exception(CustomizingErrorKeys.FormSectionUnknown, new TranslationArgument("section", Section));
        SectionRemover.EnsureNotLast(section);
        section.Element.Remove();
        SectionPlacer.Put(session, section.Element, target, TabColumn, Before, After);
        session.Changed(section);
    }
}

/// <summary>Removes a section with its cells.</summary>
/// <param name="Section">The section name or id.</param>
/// <param name="AllowRequired">Whether the last control of a required column may go.</param>
public sealed record RemoveSectionOperation(string Section, bool AllowRequired) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "removeSection";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (section, tab) = session.Section(Section);
        if (tab is null)
        {
            throw new D365Exception(CustomizingErrorKeys.FormSectionUnknown, new TranslationArgument("section", Section));
        }

        SectionRemover.EnsureNotLast(section);
        SectionRemover.Allow(session, section.Cells, AllowRequired);
        session.Changed(section);
        section.Element.Remove();
    }
}

/// <summary>Adds a tab with one section per column.</summary>
/// <param name="Tab">The tab name.</param>
/// <param name="Texts">The label by language code.</param>
/// <param name="Widths">The column widths in percent.</param>
public sealed record AddTabOperation(string Tab, IReadOnlyDictionary<int, string> Texts, IReadOnlyList<int> Widths) : FormOperation
{
    /// <summary>Gets the tab the new one goes before.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the tab the new one goes after.</summary>
    public string? After { get; init; }

    /// <inheritdoc/>
    public override string Name => "addTab";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (Widths.Count is < 1 or > 4 || Widths.Any(width => width < 1) || Widths.Sum() != 100)
        {
            throw new D365Exception(CustomizingErrorKeys.FormWidthsInvalid, new TranslationArgument("widths", string.Join(", ", Widths)));
        }

        var columns = Widths.Select((width, index) => new XElement(
            "column",
            new XAttribute("width", width.ToString(CultureInfo.InvariantCulture) + "%"),
            new XElement("sections", AddSectionOperation.Create(session, Tab + "_section_" + (index + 1).ToString(CultureInfo.InvariantCulture), Texts, 1, showLabel: false))));
        var tab = new XElement(
            "tab",
            new XAttribute("name", ValidName(Tab)),
            new XAttribute("id", session.Options.NewId()),
            new XAttribute("IsUserDefined", "1"),
            new XAttribute("verticallayout", "true"),
            new XAttribute("expanded", "true"),
            new XAttribute("showlabel", "true"),
            Labels(Texts),
            new XElement("columns", columns));
        TabPlacer.Put(session, tab, Before, After);
        foreach (var section in new FormTab(tab).Sections)
        {
            session.Changed(section);
        }
    }
}

/// <summary>Changes a tab: label, visibility, expanded state.</summary>
/// <param name="Tab">The tab name or id.</param>
public sealed record UpdateTabOperation(string Tab) : FormOperation
{
    /// <summary>Gets the new label texts by language code.</summary>
    public IReadOnlyDictionary<int, string>? Texts { get; init; }

    /// <summary>Gets whether the tab is visible.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets whether the tab is expanded.</summary>
    public bool? Expanded { get; init; }

    /// <summary>Gets whether the label is shown.</summary>
    public bool? ShowLabel { get; init; }

    /// <inheritdoc/>
    public override string Name => "updateTab";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var tab = session.Tab(Tab);
        if (Texts is not null)
        {
            FormLabels.Write(tab.Element, Texts);
        }

        SetFlag(tab.Element, "visible", Visible);
        SetFlag(tab.Element, "expanded", Expanded);
        SetFlag(tab.Element, "showlabel", ShowLabel);
    }
}

/// <summary>Moves a tab before or after another tab.</summary>
/// <param name="Tab">The tab name or id.</param>
public sealed record MoveTabOperation(string Tab) : FormOperation
{
    /// <summary>Gets the tab the moved one goes before.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the tab the moved one goes after.</summary>
    public string? After { get; init; }

    /// <inheritdoc/>
    public override string Name => "moveTab";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var tab = session.Tab(Tab);
        if (Before is null && After is null)
        {
            throw new D365Exception(CustomizingErrorKeys.FormPlacementMissing, new TranslationArgument("operation", Name));
        }

        tab.Element.Remove();
        TabPlacer.Put(session, tab.Element, Before, After);
    }
}

/// <summary>Removes a tab with its sections.</summary>
/// <param name="Tab">The tab name or id.</param>
/// <param name="AllowRequired">Whether the last control of a required column may go.</param>
public sealed record RemoveTabOperation(string Tab, bool AllowRequired) : FormOperation
{
    /// <inheritdoc/>
    public override string Name => "removeTab";

    /// <inheritdoc/>
    public override void Apply(FormEditSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var tab = session.Tab(Tab);
        if (session.Form.Tabs.Count == 1)
        {
            throw new D365Exception(CustomizingErrorKeys.FormLastElement, new TranslationArgument("name", tab.Key));
        }

        SectionRemover.Allow(session, tab.Sections.SelectMany(section => section.Cells), AllowRequired);
        foreach (var section in tab.Sections)
        {
            session.Changed(section);
        }

        tab.Element.Remove();
    }
}

/// <summary>Checks section column counts.</summary>
internal static class SectionColumns
{
    /// <summary>Checks that a section has 1 to 4 columns.</summary>
    /// <param name="columns">The count.</param>
    /// <returns>The count.</returns>
    public static int Check(int columns) =>
        columns is >= 1 and <= 4 ? columns : throw new D365Exception(CustomizingErrorKeys.FormColumnsInvalid, new TranslationArgument("value", columns));
}

/// <summary>Removal rules shared by sections and tabs.</summary>
internal static class SectionRemover
{
    /// <summary>Refuses to take the last section out of a tab column.</summary>
    /// <param name="section">The section.</param>
    public static void EnsureNotLast(FormSection section)
    {
        if (section.Element.Parent?.Elements("section").Count() == 1)
        {
            throw new D365Exception(CustomizingErrorKeys.FormLastElement, new TranslationArgument("name", section.Key));
        }
    }

    /// <summary>Allows the removal of required columns of the given cells when asked.</summary>
    /// <param name="session">The edit.</param>
    /// <param name="cells">The cells that go.</param>
    /// <param name="allow">Whether required columns may go.</param>
    public static void Allow(FormEditSession session, IEnumerable<FormCell> cells, bool allow)
    {
        foreach (var field in cells.Select(cell => cell.Control?.DataField).OfType<string>().Where(_ => allow))
        {
            session.AllowedRequired.Add(field);
        }
    }
}

/// <summary>Puts a section element into a tab column.</summary>
internal static class SectionPlacer
{
    /// <summary>Puts the section before or after another section of the tab, or at the end of a tab column.</summary>
    /// <param name="session">The edit.</param>
    /// <param name="section">The section element (not in the form).</param>
    /// <param name="tab">The tab name or id.</param>
    /// <param name="column">The tab column (1-based) when no neighbour is given.</param>
    /// <param name="before">The section it goes above.</param>
    /// <param name="after">The section it goes below.</param>
    public static void Put(FormEditSession session, XElement section, string tab, int? column, string? before, string? after)
    {
        var target = session.Tab(tab);
        if ((before ?? after) is { } name)
        {
            var neighbour = target.Sections.FirstOrDefault(other => FormDocument.Matches(other.Name, other.Id, name))
                ?? throw new D365Exception(CustomizingErrorKeys.FormSectionUnknown, new TranslationArgument("section", name));
            if (before is not null)
            {
                neighbour.Element.AddBeforeSelf(section);
            }
            else
            {
                neighbour.Element.AddAfterSelf(section);
            }

            return;
        }

        Sections(target, column).Add(section);
    }

    private static XElement Sections(FormTab tab, int? column)
    {
        var columns = tab.Columns;
        var index = (column ?? 1) - 1;
        if (index < 0 || index >= columns.Count)
        {
            throw new D365Exception(CustomizingErrorKeys.FormTabColumnInvalid, new TranslationArgument("tab", tab.Key), new TranslationArgument("column", column ?? 1));
        }

        var sections = columns[index].Element.Element("sections");
        if (sections is null)
        {
            sections = new XElement("sections");
            columns[index].Element.Add(sections);
        }

        return sections;
    }
}

/// <summary>Puts a tab element into the form.</summary>
internal static class TabPlacer
{
    /// <summary>Puts the tab before or after another tab, or last.</summary>
    /// <param name="session">The edit.</param>
    /// <param name="tab">The tab element (not in the form).</param>
    /// <param name="before">The tab it goes before.</param>
    /// <param name="after">The tab it goes after.</param>
    public static void Put(FormEditSession session, XElement tab, string? before, string? after)
    {
        if (before is not null)
        {
            session.Tab(before).Element.AddBeforeSelf(tab);
        }
        else if (after is not null)
        {
            session.Tab(after).Element.AddAfterSelf(tab);
        }
        else
        {
            var tabs = session.Form.Root.Element("tabs");
            if (tabs is null)
            {
                tabs = new XElement("tabs");
                session.Form.Root.AddFirst(tabs);
            }

            tabs.Add(tab);
        }
    }
}
