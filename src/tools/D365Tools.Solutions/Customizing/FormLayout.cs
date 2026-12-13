// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Solutions.Customizing;

/// <summary>How the Unified Interface renders a section.</summary>
public enum FormSectionMode
{
    /// <summary>
    /// No cell spans columns: every section column is rendered as its own vertical list. Rows do not line up across
    /// columns, hidden and empty cells take no space, and narrow sections stack the columns (column 1 first).
    /// </summary>
    Columns,

    /// <summary>
    /// Some cell spans columns: the section is rendered as a table whose rows line up. Hidden cells are left out before
    /// the cells are placed (the next cells of the row move left), empty cells keep their space, and narrow sections
    /// list the cells row by row.
    /// </summary>
    Table,
}

/// <summary>What happens to a cell when the section is rendered.</summary>
public enum FormCellState
{
    /// <summary>The cell is shown.</summary>
    Shown,

    /// <summary>The cell is hidden (<c>visible="false"</c>).</summary>
    Hidden,

    /// <summary>The cell has no control: blank space in table sections, nothing in column sections.</summary>
    Empty,

    /// <summary>
    /// The cell lands right of the last column (cells pushed past it by row spans): the Unified Interface does not
    /// render it at all.
    /// </summary>
    Dropped,
}

/// <summary>Where a cell is, in the XML grid and on the rendered form.</summary>
/// <param name="Cell">The cell.</param>
/// <param name="Row">The XML row (0-based), as the legacy web client places it.</param>
/// <param name="GridColumn">The grid column (0-based) after row and column spans, as the legacy web client places it.</param>
/// <param name="State">What the Unified Interface does with it.</param>
/// <param name="Column">The rendered column (0-based); -1 when not rendered.</param>
/// <param name="Line">
/// The rendered line (0-based): in table sections the table row (rows without rendered cells are skipped), in column
/// sections the position within the column. -1 when the cell takes no space.
/// </param>
/// <param name="Order">The position in the single list of a narrow (stacked) section (0-based); -1 when not shown.</param>
public sealed record FormCellPlacement(FormCell Cell, int Row, int GridColumn, FormCellState State, int Column, int Line, int Order)
{
    /// <summary>Gets the rendered row or column span start and end lines (table sections span lines with row spans).</summary>
    public int LineSpan { get; init; } = 1;

    /// <summary>Gets a value indicating whether the cell takes space on the rendered form (shown or a blank table cell).</summary>
    public bool TakesSpace => Line >= 0;
}

/// <summary>The rendered layout of one section.</summary>
/// <param name="Section">The section.</param>
/// <param name="Mode">The rendering mode.</param>
/// <param name="ColumnCount">The number of rendered columns.</param>
/// <param name="Placements">Every cell, in document order.</param>
public sealed record FormSectionLayout(FormSection Section, FormSectionMode Mode, int ColumnCount, IReadOnlyList<FormCellPlacement> Placements)
{
    /// <summary>
    /// The width per column (in CSS pixels) below which the Unified Interface stacks the columns of a section: measured
    /// on 9.1 between 320 (stacked) and 340 (side by side).
    /// </summary>
    public const int StackWidthPerColumn = 330;

    /// <summary>Gets the number of rendered lines.</summary>
    public int LineCount => Placements.Where(placement => placement.TakesSpace).Select(placement => placement.Line + placement.LineSpan).DefaultIfEmpty(0).Max();

    /// <summary>Gets the shown cells in their stacked order.</summary>
    public IEnumerable<FormCellPlacement> Shown => Placements.Where(placement => placement.State == FormCellState.Shown).OrderBy(placement => placement.Order);

    /// <summary>Gets the section width (CSS pixels) below which the columns stack.</summary>
    public int StackBelowWidth => ColumnCount > 1 ? ColumnCount * StackWidthPerColumn : 0;

    /// <summary>Finds the placement of a cell element.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The placement, or null.</returns>
    public FormCellPlacement? Of(FormCell cell) => Placements.FirstOrDefault(placement => placement.Cell.Element == cell.Element);
}

/// <summary>
/// Computes where the cells of a section end up, as the Unified Interface of Dataverse 9.1 renders them (checked
/// against the rendered page, see ADR 0056) and as the XML grid places them. Cells are placed like an HTML table: each
/// row starts at column 0, a cell takes the next column not yet blocked by a row span from above, and spans block the
/// columns and rows they cover.
/// </summary>
public static class FormLayout
{
    /// <summary>Resolves the layout of a section, header or footer.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The layout.</returns>
    public static FormSectionLayout Resolve(FormSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        var rows = section.Rows.Select(row => row.Cells).ToList();
        var all = rows.SelectMany(cells => cells).ToList();
        var grid = Place(rows, _ => true);
        return all.Any(cell => cell.ColSpan > 1) ? Table(section, rows, grid) : Columns(section, rows, grid);
    }

    /// <summary>
    /// Places the cells of rows like an HTML table. Cells for which <paramref name="include"/> is false are skipped
    /// and take no position.
    /// </summary>
    /// <param name="rows">The cells per row.</param>
    /// <param name="include">Which cells take part.</param>
    /// <returns>Row and column per cell element.</returns>
    internal static Dictionary<FormCell, (int Row, int Column)> Place(IReadOnlyList<IReadOnlyList<FormCell>> rows, Func<FormCell, bool> include)
    {
        var blocked = new HashSet<(int, int)>();
        var positions = new Dictionary<FormCell, (int, int)>();
        for (var row = 0; row < rows.Count; row++)
        {
            var column = 0;
            foreach (var cell in rows[row].Where(include))
            {
                while (blocked.Contains((row, column)))
                {
                    column++;
                }

                positions[cell] = (row, column);
                Block(blocked, row, column, cell);
                column += cell.ColSpan;
            }
        }

        return positions;
    }

    private static void Block(HashSet<(int, int)> blocked, int row, int column, FormCell cell)
    {
        for (var down = 0; down < cell.RowSpan; down++)
        {
            for (var right = 0; right < cell.ColSpan; right++)
            {
                blocked.Add((row + down, column + right));
            }
        }
    }

    // Hidden cells are left out before the table is built; rows without rendered cells collapse.
    private static FormSectionLayout Table(FormSection section, List<IReadOnlyList<FormCell>> rows, Dictionary<FormCell, (int Row, int Column)> grid)
    {
        var rendered = Place(rows, cell => cell.Visible);
        var lines = rendered.Values.Select(position => position.Row).Distinct().Order().ToList();
        var count = rendered.Select(pair => pair.Value.Column + pair.Key.ColSpan).DefaultIfEmpty(0).Max();
        var order = rendered.Where(pair => !pair.Key.IsEmpty).OrderBy(pair => pair.Value.Row).ThenBy(pair => pair.Value.Column).Select(pair => pair.Key).ToList();
        var placements = rows.SelectMany(cells => cells).Select(cell => rendered.TryGetValue(cell, out var at)
            ? new FormCellPlacement(cell, grid[cell].Row, grid[cell].Column, cell.IsEmpty ? FormCellState.Empty : FormCellState.Shown, at.Column, lines.IndexOf(at.Row), order.IndexOf(cell))
            {
                LineSpan = lines.Count(line => line >= at.Row && line < at.Row + cell.RowSpan),
            }
            : new FormCellPlacement(cell, grid[cell].Row, grid[cell].Column, FormCellState.Hidden, -1, -1, -1));
        return new FormSectionLayout(section, FormSectionMode.Table, count, [.. placements]);
    }

    // Every cell keeps its grid position; each column lists its shown cells from top to bottom.
    private static FormSectionLayout Columns(FormSection section, List<IReadOnlyList<FormCell>> rows, Dictionary<FormCell, (int Row, int Column)> grid)
    {
        var count = rows.Select(cells => cells.Count).DefaultIfEmpty(0).Max();
        var shown = rows.SelectMany(cells => cells)
            .Where(cell => cell.Visible && !cell.IsEmpty && grid[cell].Column < count)
            .OrderBy(cell => grid[cell].Column).ThenBy(cell => grid[cell].Row)
            .ToList();
        var placements = rows.SelectMany(cells => cells).Select(cell =>
        {
            var (row, column) = grid[cell];
            var index = shown.IndexOf(cell);
            return index < 0
                ? new FormCellPlacement(cell, row, column, Unshown(cell, column, count), -1, -1, -1)
                : new FormCellPlacement(cell, row, column, FormCellState.Shown, column, shown.Take(index).Count(other => grid[other].Column == column), index);
        });
        return new FormSectionLayout(section, FormSectionMode.Columns, count, [.. placements]);
    }

    private static FormCellState Unshown(FormCell cell, int column, int count) =>
        column >= count ? FormCellState.Dropped : cell.Visible ? FormCellState.Empty : FormCellState.Hidden;
}
