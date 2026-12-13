// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// Where a new or moved cell goes: before or after a control (in the same rendered column), or in a section at a
/// rendered column and row (1-based, as the map shows them), or at the end of a section (of one column, if given).
/// </summary>
public sealed record FormPlacement
{
    /// <summary>Gets the control the cell goes right above.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the control the cell goes right below.</summary>
    public string? After { get; init; }

    /// <summary>Gets the section (name or id, or <c>header</c> or <c>footer</c>).</summary>
    public string? Section { get; init; }

    /// <summary>Gets the rendered column (1-based) in <see cref="Section"/>.</summary>
    public int? Column { get; init; }

    /// <summary>Gets the rendered row (1-based) in <see cref="Section"/>; without it the cell goes to the end.</summary>
    public int? Row { get; init; }
}

/// <summary>Where a control rendered after an edit.</summary>
/// <param name="Control">The control id.</param>
/// <param name="Tab">The tab name, or null in the header and footer.</param>
/// <param name="Section">The section name.</param>
/// <param name="Column">The rendered column (1-based), 0 when the cell is hidden.</param>
/// <param name="Row">The rendered row (1-based), 0 when the cell is hidden.</param>
public sealed record FormPosition(string Control, string? Tab, string Section, int Column, int Row);

/// <summary>What an edit needs besides the operations.</summary>
/// <param name="Required">The required columns of the table.</param>
/// <param name="NewId">Creates ids in the form XML style.</param>
public sealed record FormEditOptions(IReadOnlySet<string> Required, Func<string> NewId);

/// <summary>The result of an edit.</summary>
/// <param name="Sections">The names of the changed sections, in the order they were first changed.</param>
/// <param name="Placed">Where the added and moved controls render after all operations, each once; controls a later operation removed are left out.</param>
/// <param name="RemovedRequired">Required columns whose last control was removed with <c>allowRequired</c>.</param>
public sealed record FormEditResult(IReadOnlyList<string> Sections, IReadOnlyList<FormPosition> Placed, IReadOnlyList<string> RemovedRequired);

/// <summary>Applies operations to a form, one after the other; each operation sees the result of the ones before.</summary>
public static class FormEditor
{
    /// <summary>Applies the operations.</summary>
    /// <param name="form">The form; changed in place.</param>
    /// <param name="operations">The operations.</param>
    /// <param name="options">Required columns and the id source.</param>
    /// <returns>What changed.</returns>
    /// <exception cref="D365Exception">An operation is invalid; the form may be partly changed and must be discarded.</exception>
    public static FormEditResult Apply(FormDocument form, IReadOnlyList<FormOperation> operations, FormEditOptions options)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(options);
        var before = Fields(form);
        var session = new FormEditSession(form, options);
        foreach (var operation in operations)
        {
            operation.Apply(session);
        }

        var lost = options.Required.Where(column => before.Contains(column) && !Fields(form).Contains(column)).Order(StringComparer.Ordinal).ToList();
        if (lost.FirstOrDefault(column => !session.AllowedRequired.Contains(column)) is { } refused)
        {
            throw new D365Exception(CustomizingErrorKeys.FormRequiredRemoved, new TranslationArgument("column", refused));
        }

        FormChecks.EnsureUniqueIds(form);
        var placed = session.Placed.Distinct(StringComparer.OrdinalIgnoreCase).Where(control => form.FindControl(control) is not null);
        return new FormEditResult(session.Sections, [.. placed.Select(session.Position)], lost);
    }

    private static HashSet<string> Fields(FormDocument form) =>
        new(form.Cells().Select(location => location.Cell.Control?.DataField).OfType<string>(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>The state of one edit: the form, the options and what changed so far.</summary>
public sealed class FormEditSession
{
    internal FormEditSession(FormDocument form, FormEditOptions options)
    {
        Form = form;
        Options = options;
    }

    /// <summary>Gets the form.</summary>
    public FormDocument Form { get; }

    /// <summary>Gets the options.</summary>
    public FormEditOptions Options { get; }

    /// <summary>Gets the changed sections.</summary>
    public List<string> Sections { get; } = [];

    /// <summary>Gets the controls that were added or moved.</summary>
    public List<string> Placed { get; } = [];

    /// <summary>Gets the required columns that may lose their last control.</summary>
    public HashSet<string> AllowedRequired { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds a control.</summary>
    /// <param name="name">The control id or bound column.</param>
    /// <returns>The location.</returns>
    public FormCellLocation Control(string name) =>
        Form.FindControl(name) ?? throw new D365Exception(CustomizingErrorKeys.FormControlUnknown, new TranslationArgument("control", name));

    /// <summary>Finds a section, the header or the footer.</summary>
    /// <param name="name">The name or id.</param>
    /// <returns>The section with its tab.</returns>
    public (FormSection Section, FormTab? Tab) Section(string name) =>
        Form.FindSection(name) ?? throw new D365Exception(CustomizingErrorKeys.FormSectionUnknown, new TranslationArgument("section", name));

    /// <summary>Finds a tab.</summary>
    /// <param name="name">The name or id.</param>
    /// <returns>The tab.</returns>
    public FormTab Tab(string name) =>
        Form.FindTab(name) ?? throw new D365Exception(CustomizingErrorKeys.FormTabUnknown, new TranslationArgument("tab", name));

    /// <summary>Records a changed section.</summary>
    /// <param name="section">The section.</param>
    public void Changed(FormSection section)
    {
        if (!Sections.Contains(section.Key))
        {
            Sections.Add(section.Key);
        }
    }

    /// <summary>Reads the grid of a section for an edit.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The grid.</returns>
    internal FormGrid Grid(FormSection section) => FormGrid.Read(section, Options.NewId, Form.FirstLanguage);

    /// <summary>Removes a cell from its section (or the header or footer).</summary>
    /// <param name="location">The cell.</param>
    /// <returns>The cell element, detached.</returns>
    internal XElement Take(FormCellLocation location)
    {
        Changed(location.Section);
        if (!location.Section.IsSection)
        {
            location.Cell.Element.Remove();
            return location.Cell.Element;
        }

        var grid = Grid(location.Section);
        grid.Detach(location.Cell.Element);
        grid.Write();
        return location.Cell.Element;
    }

    /// <summary>Puts a cell where the placement says and checks that it renders there.</summary>
    /// <param name="cell">The cell element (not in the form).</param>
    /// <param name="placement">Where it goes.</param>
    /// <param name="operation">The operation name, for errors.</param>
    internal void Put(XElement cell, FormPlacement placement, string operation)
    {
        var target = Target(placement, operation);
        Changed(target.Section);
        if (target.Section.IsSection)
        {
            FormCellPlacer.Place(this, target, cell, placement);
        }
        else
        {
            FormCellPlacer.Strip(target, cell, placement);
        }

        var control = new FormCell(cell).Control?.Id;
        if (control is not null)
        {
            Placed.Add(control);
        }
    }

    /// <summary>Where a control renders now.</summary>
    /// <param name="control">The control id.</param>
    /// <returns>The position.</returns>
    internal FormPosition Position(string control)
    {
        var location = Control(control);
        var placement = FormLayout.Resolve(location.Section).Of(location.Cell)!;
        return new FormPosition(control, location.Tab?.Key, location.Section.Key, placement.Column + 1, placement.Line + 1);
    }

    private (FormSection Section, FormTab? Tab, FormCellLocation? Anchor) Target(FormPlacement placement, string operation)
    {
        if ((placement.Before ?? placement.After) is { } name)
        {
            var anchor = Control(name);
            return (anchor.Section, anchor.Tab, anchor);
        }

        var (section, tab) = placement.Section is { } given ? Section(given) : throw new D365Exception(CustomizingErrorKeys.FormPlacementMissing, new TranslationArgument("operation", operation));
        return (section, tab, null);
    }
}

/// <summary>Places cells on the grid of a section, or in the header or footer row.</summary>
internal static class FormCellPlacer
{
    /// <summary>Places a cell in a section and checks the rendered position.</summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The section and the anchor.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="placement">The placement.</param>
    public static void Place(FormEditSession session, (FormSection Section, FormTab? Tab, FormCellLocation? Anchor) target, XElement cell, FormPlacement placement)
    {
        var grid = session.Grid(target.Section);
        var item = new FormGridItem(cell, 0, 0);
        (int Column, int Line)? expected = null;
        if (target.Anchor is { } anchor)
        {
            Anchored(grid, item, anchor, placement.Before is not null);
        }
        else
        {
            expected = Positioned(grid, item, target.Section, placement);
        }

        grid.Write();
        var layout = FormLayout.Resolve(target.Section);
        var placed = layout.Of(new FormCell(cell));

        // A safety net: the placement rules above put every cell where it was asked to go, so this never fails in the tests.
        // Stryker disable Logical,Equality,Statement,String : the check cannot fail for the placements the rules produce.
        var ok = placed is { State: not FormCellState.Dropped }
            && (placed.State != FormCellState.Shown || Fits(layout, placed, expected, target.Anchor, placement.Before is not null));
        if (!ok)
        {
            throw new D365Exception(CustomizingErrorKeys.FormPlacementFailed, new TranslationArgument("control", new FormCell(cell).Name));
        }

        // Stryker restore Logical,Equality,Statement,String
    }

    /// <summary>Places a cell in the header or footer: next to the anchor in its row, or at the end of the last row.</summary>
    /// <param name="target">The header or footer and the anchor.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="placement">The placement.</param>
    public static void Strip((FormSection Section, FormTab? Tab, FormCellLocation? Anchor) target, XElement cell, FormPlacement placement)
    {
        if (target.Anchor is { } anchor)
        {
            if (placement.Before is not null)
            {
                anchor.Cell.Element.AddBeforeSelf(cell);
            }
            else
            {
                anchor.Cell.Element.AddAfterSelf(cell);
            }

            return;
        }

        var rows = target.Section.Element.Element("rows") ?? new XElement("rows");
        if (rows.Parent is null)
        {
            target.Section.Element.Add(rows);
        }

        var row = rows.Elements("row").LastOrDefault() ?? new XElement("row");
        if (row.Parent is null)
        {
            rows.Add(row);
        }

        row.Add(cell);
    }

    private static void Anchored(FormGrid grid, FormGridItem item, FormCellLocation anchor, bool before)
    {
        if (grid.Find(anchor.Cell.Element) is not { } at)
        {
            // A hidden cell of a table section has no slot: the new cell goes to the end of the section.
            Append(grid, item, null);
            return;
        }

        Insert(grid, item, before ? at.Row : at.Row + at.RowSpan, at.Column, before);
    }

    // The placed cell is at the requested slot, or right above or below a shown anchor in the anchor's column.
    private static bool Fits(FormSectionLayout layout, FormCellPlacement placed, (int Column, int Line)? expected, FormCellLocation? anchor, bool before)
    {
        if (expected is { } at)
        {
            return (placed.Column, placed.Line) == at;
        }

        if (anchor is null || layout.Of(anchor.Cell) is not { State: FormCellState.Shown } next)
        {
            return true;
        }

        // Stryker disable once Logical : part of the safety net, see Place.
        return placed.Column == next.Column && (before ? placed.Line + placed.LineSpan == next.Line : placed.Line == next.Line + next.LineSpan);
    }

    private static (int Column, int Line)? Positioned(FormGrid grid, FormGridItem item, FormSection section, FormPlacement placement)
    {
        var column = placement.Column is { } given ? given - 1 : (int?)null;
        if (column is { } index && (index < 0 || index >= grid.ColumnCount) || placement.Row is < 1)
        {
            throw Outside(section, placement, grid.ColumnCount);
        }

        if (placement.Row is not { } row)
        {
            Append(grid, item, column);
            return null;
        }

        return At(grid, item, section, placement, column ?? 0, row - 1);
    }

    private static (int Column, int Line) At(FormGrid grid, FormGridItem item, FormSection section, FormPlacement placement, int column, int line)
    {
        var rows = grid.Mode == FormSectionMode.Columns ? [.. grid.ColumnItems(column).Select(other => other.Row)] : grid.LineRows();
        if (line > rows.Count)
        {
            throw Outside(section, placement, grid.ColumnCount);
        }

        if (line == rows.Count)
        {
            grid.Place(item, grid.Mode == FormSectionMode.Columns ? ColumnEnd(grid, column) : grid.RowCount, column);
        }
        else if (grid.Mode == FormSectionMode.Columns)
        {
            Insert(grid, item, rows[line], column, before: true);
        }
        else if (grid.IsFree(rows[line], column, 1, 1))
        {
            grid.Place(item, rows[line], column);
        }
        else
        {
            grid.InsertRow(rows[line]);
            grid.Place(item, rows[line], column);
        }

        return (column, line);
    }

    // The free slot right above (before) or the slot right below (after) is used, else the column (column section) or the rows (table section) move down.
    private static void Insert(FormGrid grid, FormGridItem item, int row, int column, bool before)
    {
        var free = before ? row - 1 : row;
        if (grid.IsFree(free, column, 1, 1))
        {
            grid.Place(item, free, column);
            return;
        }

        if (grid.Mode == FormSectionMode.Columns)
        {
            grid.Shift(column, row, 1);
        }
        else
        {
            grid.InsertRow(row);
        }

        grid.Place(item, row, column);
    }

    private static void Append(FormGrid grid, FormGridItem item, int? column)
    {
        if (column is { } index)
        {
            grid.Place(item, ColumnEnd(grid, index), index);
            return;
        }

        var last = grid.Items.OrderBy(other => other.Row).ThenBy(other => other.Column).LastOrDefault();
        var next = last is null ? 0 : last.Column + last.ColSpan;
        if (last is not null && grid.IsFree(last.Row, next, 1, 1))
        {
            grid.Place(item, last.Row, next);
            return;
        }

        grid.Place(item, grid.Items.Select(other => other.Row + other.RowSpan).DefaultIfEmpty(0).Max(), 0);
    }

    private static int ColumnEnd(FormGrid grid, int column) =>
        grid.Items.Where(item => item.Column <= column && item.Column + item.ColSpan > column).Select(item => item.Row + item.RowSpan).DefaultIfEmpty(0).Max();

    private static D365Exception Outside(FormSection section, FormPlacement placement, int columns) => new(
        CustomizingErrorKeys.FormPositionInvalid,
        new TranslationArgument("section", section.Key),
        new TranslationArgument("column", placement.Column ?? 1),
        new TranslationArgument("row", placement.Row ?? 0),
        new TranslationArgument("columns", columns));
}
