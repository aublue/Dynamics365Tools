// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>A cell placed on the editable grid of a section.</summary>
internal sealed class FormGridItem(XElement cell, int row, int column)
{
    /// <summary>Gets the cell element.</summary>
    public XElement Cell { get; } = cell;

    /// <summary>Gets or sets the row (0-based).</summary>
    public int Row { get; set; } = row;

    /// <summary>Gets or sets the column (0-based).</summary>
    public int Column { get; set; } = column;

    /// <summary>Gets or sets the row span.</summary>
    public int RowSpan { get; set; } = FormXml.Span(cell, "rowspan");

    /// <summary>Gets or sets the column span.</summary>
    public int ColSpan { get; set; } = FormXml.Span(cell, "colspan");

    /// <summary>Gets the hidden cells written right before this cell (table sections leave them out when rendering).</summary>
    public List<XElement> Riders { get; } = [];

    /// <summary>Gets a value indicating whether the cell is hidden.</summary>
    public bool Hidden => !FormXml.Flag(Cell, "visible", true);

    /// <summary>Gets a value indicating whether the item covers a slot.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>Whether it covers it.</returns>
    public bool Covers(int row, int column) => row >= Row && row < Row + RowSpan && column >= Column && column < Column + ColSpan;
}

/// <summary>
/// The cells of one section on a grid of slots, in the coordinates the Unified Interface renders (see
/// <see cref="FormLayout"/>). Edits move items on the grid; <see cref="Write"/> writes the rows back so that every
/// item renders in its slot: free slots between cells become empty cells (which take no space in column sections and
/// stay blank in table sections), and hidden cells are kept where they do not disturb the rendering.
/// </summary>
internal sealed class FormGrid
{
    private readonly FormSection _section;
    private readonly Func<string> _newId;
    private readonly int _language;
    private readonly Dictionary<int, Queue<XElement>> _fillers = [];
    private readonly Dictionary<int, List<XElement>> _trailing = [];
    private bool _dropBlanks;

    private FormGrid(FormSection section, FormSectionLayout layout, Func<string> newId, int language)
    {
        _section = section;
        _newId = newId;
        _language = language;
        Mode = layout.Mode;
        ColumnCount = Math.Max(1, layout.ColumnCount);
        RowCount = section.Rows.Count;
    }

    /// <summary>Gets the mode the grid was read in.</summary>
    public FormSectionMode Mode { get; }

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount { get; private set; }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount { get; private set; }

    /// <summary>Gets the placed cells.</summary>
    public List<FormGridItem> Items { get; } = [];

    /// <summary>Reads the grid of a section.</summary>
    /// <param name="section">The section.</param>
    /// <param name="newId">Creates ids for new empty cells.</param>
    /// <param name="language">The language code of the empty label of new empty cells.</param>
    /// <returns>The grid.</returns>
    /// <exception cref="D365Exception">The section has cells that the Unified Interface does not render.</exception>
    public static FormGrid Read(FormSection section, Func<string> newId, int language)
    {
        var layout = FormLayout.Resolve(section);
        if (layout.Placements.FirstOrDefault(placement => placement.State == FormCellState.Dropped) is { } dropped)
        {
            throw new D365Exception(CustomizingErrorKeys.FormCellDropped, new TranslationArgument("control", dropped.Cell.Name), new TranslationArgument("section", section.Name));
        }

        var grid = new FormGrid(section, layout, newId, language);
        foreach (var row in section.Rows.Select((row, index) => (row, index)))
        {
            grid.ReadRow(row.row, row.index, layout);
        }

        return grid;
    }

    /// <summary>Finds the item of a cell.</summary>
    /// <param name="cell">The cell element.</param>
    /// <returns>The item, or null when the cell is hidden in a table section.</returns>
    public FormGridItem? Find(XElement cell) => Items.FirstOrDefault(item => item.Cell == cell);

    /// <summary>Returns whether the slots of a span are on the grid and free.</summary>
    /// <param name="row">The top row.</param>
    /// <param name="column">The left column.</param>
    /// <param name="rowSpan">The row span.</param>
    /// <param name="colSpan">The column span.</param>
    /// <returns>Whether they are free.</returns>
    public bool IsFree(int row, int column, int rowSpan, int colSpan) =>
        row >= 0 && column >= 0 && column + colSpan <= ColumnCount
        && !Items.Any(item => item.Row < row + rowSpan && row < item.Row + item.RowSpan && item.Column < column + colSpan && column < item.Column + item.ColSpan);

    /// <summary>Places an item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    public void Place(FormGridItem item, int row, int column)
    {
        item.Row = row;
        item.Column = column;
        Items.Add(item);
        RowCount = Math.Max(RowCount, row + item.RowSpan);
    }

    /// <summary>
    /// Takes a cell off the grid: a placed item (a column section closes the gap in its column, a table section drops
    /// rows that become blank) or a hidden cell of a table section.
    /// </summary>
    /// <param name="cell">The cell element.</param>
    /// <returns>The item, to be placed again by a move.</returns>
    public FormGridItem Detach(XElement cell)
    {
        if (Find(cell) is { } item)
        {
            Remove(item);
            return item;
        }

        foreach (var riders in Items.Select(other => other.Riders).Concat(_trailing.Values))
        {
            riders.Remove(cell);
        }

        return new FormGridItem(cell, 0, 0);
    }

    /// <summary>Takes an item off the grid; a column section closes the gap in the column.</summary>
    /// <param name="item">The item.</param>
    public void Remove(FormGridItem item)
    {
        Items.Remove(item);
        (NextInRow(item.Row, item.Column)?.Riders ?? Trailing(item.Row)).InsertRange(0, item.Riders);
        item.Riders.Clear();
        if (Mode == FormSectionMode.Columns)
        {
            Shift(item.Column, item.Row + item.RowSpan, -item.RowSpan);
            return;
        }

        for (var row = item.Row + item.RowSpan - 1; row >= item.Row; row--)
        {
            DeleteRowIfBlank(row);
        }
    }

    /// <summary>Moves the items of a column from a row on down (or up) by some rows.</summary>
    /// <param name="column">The column.</param>
    /// <param name="from">The first row that moves.</param>
    /// <param name="by">The number of rows (negative moves up).</param>
    public void Shift(int column, int from, int by)
    {
        foreach (var item in Items.Where(item => item.Column == column && item.Row >= from))
        {
            item.Row += by;
        }

        RowCount = Math.Max(RowCount, Items.Select(item => item.Row + item.RowSpan).DefaultIfEmpty(0).Max());
    }

    /// <summary>Inserts an empty row; items that span across it grow by one row.</summary>
    /// <param name="at">The index of the new row.</param>
    public void InsertRow(int at)
    {
        foreach (var item in Items)
        {
            if (item.Row >= at)
            {
                item.Row++;
            }
            else if (item.Row + item.RowSpan > at)
            {
                item.RowSpan++;
            }
        }

        Renumber(at, 1);
        RowCount++;
    }

    /// <summary>The XML rows that hold shown lines, in order: the rows where a visible item starts.</summary>
    /// <returns>The rows.</returns>
    public IReadOnlyList<int> LineRows() => [.. Items.Where(item => !item.Hidden).Select(item => item.Row).Distinct().Order()];

    /// <summary>The visible items of a column, top to bottom (column sections only list items that are not empty).</summary>
    /// <param name="column">The column.</param>
    /// <returns>The items.</returns>
    public IReadOnlyList<FormGridItem> ColumnItems(int column) =>
        [.. Items.Where(item => item.Column == column && !item.Hidden && !IsEmptyCell(item.Cell)).OrderBy(item => item.Row)];

    /// <summary>Lays the items out again in another number of columns, keeping the reading order of the rendered form.</summary>
    /// <param name="columns">The new number of columns.</param>
    public void Reflow(int columns)
    {
        var ordered = Mode == FormSectionMode.Columns
            ? Items.OrderBy(item => item.Column).ThenBy(item => item.Row).ToList()
            : Items.OrderBy(item => item.Row).ThenBy(item => item.Column).ToList();
        Items.Clear();
        ColumnCount = columns;
        RowCount = 0;
        _fillers.Clear();
        if (Mode == FormSectionMode.Columns)
        {
            FillColumns(ordered, columns);
            return;
        }

        foreach (var item in ordered)
        {
            item.ColSpan = Math.Min(item.ColSpan, columns);
            var (row, column) = NextFree(item);
            Place(item, row, column);
        }
    }

    /// <summary>Writes the rows of the section from the grid.</summary>
    public void Write()
    {
        var table = Items.Any(item => item.ColSpan > 1) || Items.SelectMany(item => item.Riders).Concat(_trailing.Values.SelectMany(list => list)).Any(cell => FormXml.Span(cell, "colspan") > 1);
        Settle(table ? FormSectionMode.Table : FormSectionMode.Columns);
        var rows = _section.Element.Element("rows");
        if (rows is null)
        {
            rows = new XElement("rows");
            _section.Element.Add(rows);
        }

        // Detach the cells first: adding an element that still has a parent would add a copy.
        foreach (var cell in rows.Descendants("cell").ToList())
        {
            cell.Remove();
        }

        // A section without cells keeps one row of empty cells: it holds the column count of the section.
        rows.ReplaceNodes(Items.Count == 0 ? [Blank()] : Enumerable.Range(0, RowCount).Select(WriteRow));
    }

    private static bool IsEmptyCell(XElement cell) => new FormCell(cell).IsEmpty;

    private void ReadRow(FormRow row, int index, FormSectionLayout layout)
    {
        var pending = new List<XElement>();
        foreach (var cell in row.Cells)
        {
            var placement = layout.Of(cell)!;
            if (placement.Column < 0 && Mode == FormSectionMode.Table)
            {
                pending.Add(cell.Element);
            }
            else if (IsFiller(cell))
            {
                Filler(index).Enqueue(cell.Element);
            }
            else
            {
                var item = new FormGridItem(cell.Element, index, Mode == FormSectionMode.Table ? placement.Column : placement.GridColumn);
                item.Riders.AddRange(pending);
                pending.Clear();
                Items.Add(item);
            }
        }

        Trailing(index).AddRange(pending);
        RowCount = Math.Max(RowCount, Items.Select(item => item.Row + item.RowSpan).DefaultIfEmpty(0).Max());
    }

    // Visible empty cells of one slot are interchangeable blanks; they are reused for free slots of their row.
    private static bool IsFiller(FormCell cell) => cell.IsEmpty && cell.Visible && cell.ColSpan == 1 && cell.RowSpan == 1;

    private Queue<XElement> Filler(int row) => _fillers.TryGetValue(row, out var queue) ? queue : _fillers[row] = new Queue<XElement>();

    private List<XElement> Trailing(int row) => _trailing.TryGetValue(row, out var list) ? list : _trailing[row] = [];

    private void Renumber(int at, int by)
    {
        Move(_fillers, at, by);
        Move(_trailing, at, by);
    }

    private static void Move<T>(Dictionary<int, T> store, int at, int by)
    {
        // Stryker disable once Equality : rows always move by one, never by zero.
        var moved = store.Where(pair => pair.Key >= at).OrderBy(pair => by > 0 ? -pair.Key : pair.Key).ToList();
        foreach (var (row, value) in moved)
        {
            store.Remove(row);
            store[row + by] = value;
        }
    }

    // A table row that nothing covers and that holds no hidden cells is removed, so no blank line stays behind.
    private void DeleteRowIfBlank(int row)
    {
        if (Items.Any(item => item.Row <= row && item.Row + item.RowSpan > row) || Trailing(row).Count > 0)
        {
            return;
        }

        _fillers.Remove(row);
        foreach (var item in Items)
        {
            // Stryker disable once Equality : no cell starts in a blank row.
            item.Row -= item.Row > row ? 1 : 0;
        }

        Move(_fillers, row + 1, -1);
        Move(_trailing, row + 1, -1);
        RowCount--;
    }

    private void FillColumns(List<FormGridItem> ordered, int columns)
    {
        var height = ordered.Sum(item => item.RowSpan);
        var perColumn = (height + columns - 1) / columns;
        var (row, column) = (0, 0);
        foreach (var item in ordered)
        {
            if (row >= perColumn)
            {
                (row, column) = (0, column + 1);
            }

            Place(item, row, column);
            row += item.RowSpan;
        }
    }

    private (int Row, int Column) NextFree(FormGridItem item)
    {
        for (var row = 0; ; row++)
        {
            // Stryker disable once Equality,Arithmetic : slots past the right edge are never free.
            for (var column = 0; column + item.ColSpan <= ColumnCount; column++)
            {
                if (IsFree(row, column, item.RowSpan, item.ColSpan) && !Items.Any(other => IsAfter(other, row, column)))
                {
                    return (row, column);
                }
            }
        }
    }

    // A cell in the same slot is never after it: the slot would not be free.
    private static bool IsAfter(FormGridItem other, int row, int column) =>
        other.Row > row || (other.Row == row && Right(other.Column, column));

    // Stryker disable once Equality : an item in the same slot makes the slot taken, so equal columns never reach here.
    private static bool Right(int column, int of) => column > of;

    // The cell is off the grid already, so no other cell of its row has its column.
    private FormGridItem? NextInRow(int row, int column) =>
        Items.Where(other => other.Row == row).Where(other => Right(other.Column, column)).MinBy(other => other.Column);

    // Hidden cells take a slot in column sections but none in table sections; move them so that every visible cell keeps its slot.
    private void Settle(FormSectionMode mode)
    {
        if (mode == FormSectionMode.Table)
        {
            // Blank cells take no space in column sections but make blank lines in tables: rows without cells lose them.
            _dropBlanks = Mode == FormSectionMode.Columns;
            HiddenToRiders();
        }
        else
        {
            RidersToSlots();
        }
    }

    private void HiddenToRiders()
    {
        foreach (var hidden in Items.Where(item => item.Hidden).ToList())
        {
            Items.Remove(hidden);
            (NextInRow(hidden.Row, hidden.Column)?.Riders ?? Trailing(hidden.Row)).AddRange([.. hidden.Riders, hidden.Cell]);
        }
    }

    private void RidersToSlots()
    {
        var riders = Items.SelectMany(item => item.Riders.Select(cell => (item.Row, Cell: cell)))
            .Concat(_trailing.SelectMany(pair => pair.Value.Select(cell => (Row: pair.Key, Cell: cell))))
            .ToList();
        foreach (var item in Items)
        {
            item.Riders.Clear();
        }

        _trailing.Clear();
        foreach (var (row, cell) in riders)
        {
            var column = Enumerable.Range(0, ColumnCount).Where(index => IsFree(row, index, 1, 1)).Cast<int?>().FirstOrDefault();
            Place(new FormGridItem(cell, 0, 0), column is null ? RowCount : row, column ?? 0);
        }
    }

    // Rows with cells get every free slot filled; rows without (only hidden cells or blanks) keep what they had.
    private XElement WriteRow(int row)
    {
        var element = new XElement("row");
        var cells = Items.Any(item => item.Covers(row, item.Column))
            ? Enumerable.Range(0, ColumnCount).SelectMany(column => Slot(row, column)).ToList()
            : _dropBlanks ? [] : [.. Filler(row)];
        element.Add(cells, Trailing(row));
        return element;
    }

    private XElement Blank() => new("row", Enumerable.Range(0, ColumnCount).Select(_ => Filler(0).Count > 0 ? Filler(0).Dequeue() : EmptyCell()).ToList(), Trailing(0));

    // What a slot writes: the riders and the cell that starts there, nothing under a span, else an empty cell.
    private IEnumerable<XElement> Slot(int row, int column)
    {
        if (Items.FirstOrDefault(item => item.Row == row && item.Column == column) is { } item)
        {
            return [.. item.Riders, Spans(item)];
        }

        return Items.Any(other => other.Covers(row, column)) ? [] : [Filler(row).Count > 0 ? Filler(row).Dequeue() : EmptyCell()];
    }

    private static XElement Spans(FormGridItem item)
    {
        SetSpan(item.Cell, "colspan", item.ColSpan);
        SetSpan(item.Cell, "rowspan", item.RowSpan);
        return item.Cell;
    }

    private static void SetSpan(XElement cell, string name, int span)
    {
        if (span > 1)
        {
            cell.SetAttributeValue(name, span.ToString(CultureInfo.InvariantCulture));
        }
        else if (cell.Attribute(name) is not null)
        {
            cell.SetAttributeValue(name, "1");
        }
    }

    private XElement EmptyCell() => new(
        "cell",
        new XAttribute("id", _newId()),
        new XAttribute("showlabel", "false"),
        new XElement("labels", new XElement("label", new XAttribute("description", string.Empty), new XAttribute("languagecode", _language.ToString(CultureInfo.InvariantCulture)))));
}
