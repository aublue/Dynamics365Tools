// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// Draws a form as plain text the way the Unified Interface shows it on a wide screen: tabs, their columns, and per
/// section a grid of control names. Table sections keep their rows (a row span continues with <c>^</c>); column
/// sections list each column from the top. Marks: <c>*</c> required column, <c>(ro)</c> read-only, kinds of unbound
/// controls in brackets; hidden cells are listed below their grid.
/// </summary>
public static class FormMap
{
    /// <summary>The width of one grid column in characters.</summary>
    public const int CellWidth = 22;

    /// <summary>Draws the whole form.</summary>
    /// <param name="form">The form.</param>
    /// <param name="required">The required columns, marked with <c>*</c>; may be empty.</param>
    /// <param name="language">The language of tab and section labels (others when a label lacks it).</param>
    /// <returns>The map.</returns>
    public static string Render(FormDocument form, IReadOnlySet<string> required, int language = 1033)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = new List<string>();
        if (form.Header is { } header)
        {
            lines.Add(Strip("Header", header, required));
        }

        foreach (var tab in form.Tabs)
        {
            lines.AddRange(Tab(tab, required, language));
        }

        if (form.Footer is { } footer)
        {
            lines.Add(Strip("Footer", footer, required));
        }

        return string.Join("\n", lines);
    }

    /// <summary>Draws one section with its title line, grid and hidden cells.</summary>
    /// <param name="section">The section.</param>
    /// <param name="required">The required columns.</param>
    /// <param name="language">The language of the section label.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> Section(FormSection section, IReadOnlySet<string> required, int language = 1033)
    {
        // Stryker disable once Statement : resolving the layout rejects null the same way.
        ArgumentNullException.ThrowIfNull(section);
        var layout = FormLayout.Resolve(section);
        var title = (section.IsSection ? "Section " + Title(FormLabels.Pick(section.Labels, language), section.Key) : section.Key == "header" ? "Header" : "Footer")
            + ", " + layout.Mode.ToString().ToLowerInvariant() + " layout, " + Count(layout.ColumnCount, "column") + Hidden(section.Visible);
        var lines = new List<string> { title };
        lines.AddRange(Grid(layout, required));
        var unshown = layout.Placements.Where(placement => placement.State is FormCellState.Hidden or FormCellState.Dropped && !placement.Cell.IsEmpty).ToList();
        if (unshown.Count > 0)
        {
            lines.Add("Not shown: " + string.Join(", ", unshown.Select(placement => Name(placement.Cell, required) + " (" + placement.State.ToString().ToLowerInvariant() + ")")));
        }

        return lines;
    }

    /// <summary>Pads a text to <paramref name="width"/> characters, or cuts it with <c>..</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="width">The available width.</param>
    /// <returns>The text.</returns>
    internal static string Fit(string text, int width) => text.Length <= width ? text.PadRight(width) : text[..(width - 2)] + "..";

    /// <summary>The name of a cell with marks.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="required">The required columns.</param>
    /// <returns>The name.</returns>
    internal static string Name(FormCell cell, IReadOnlySet<string> required)
    {
        var control = cell.Control;
        var mark = control?.DataField is { } field && required.Contains(field) ? "*" : string.Empty;
        return Kind(control) + cell.Name + mark + (control?.Disabled == true ? " (ro)" : string.Empty);
    }

    private static string Kind(FormControl? control) =>
        control?.Kind is { } kind && kind is not (FormControlKinds.Field or FormControlKinds.Spacer) ? "[" + kind + "] " : string.Empty;

    private static IEnumerable<string> Tab(FormTab tab, IReadOnlySet<string> required, int language)
    {
        var columns = tab.Columns;
        yield return "Tab " + Title(FormLabels.Pick(tab.Labels, language), tab.Key) + " [" + string.Join(" | ", columns.Select(column => column.Width)) + "]" + Hidden(tab.Visible);
        for (var index = 0; index < columns.Count; index++)
        {
            yield return "  Column " + (index + 1) + " (" + columns[index].Width + ")";
            foreach (var line in columns[index].Sections.SelectMany(section => Section(section, required, language)))
            {
                yield return "    " + line;
            }
        }
    }

    private static string Strip(string title, FormSection section, IReadOnlySet<string> required)
    {
        var shown = FormLayout.Resolve(section).Shown.Select(placement => Name(placement.Cell, required)).ToList();
        return title + ": " + (shown.Count == 0 ? "-" : string.Join(" | ", shown));
    }

    private static string Title(string label, string name) => "\"" + label + "\" (" + (name.Length == 0 ? "-" : name) + ")";

    private static string Hidden(bool visible) => visible ? string.Empty : " (hidden)";

    private static string Count(int count, string noun) => count + " " + noun + (count == 1 ? string.Empty : "s");

    private static IEnumerable<string> Grid(FormSectionLayout layout, IReadOnlySet<string> required)
    {
        if (layout.ColumnCount == 0)
        {
            yield return "(empty)";
            yield break;
        }

        var columns = layout.ColumnCount;
        var border = "+" + string.Concat(Enumerable.Repeat(new string('-', CellWidth + 2) + "+", columns));
        yield return border;
        for (var line = 0; line < layout.LineCount; line++)
        {
            yield return Line(layout, line, columns, required);
        }

        yield return border;
    }

    private static string Line(FormSectionLayout layout, int line, int columns, IReadOnlySet<string> required)
    {
        var text = new StringBuilder("|");
        var column = 0;
        while (column < columns)
        {
            var (content, span) = Slot(layout, line, column, required);
            var width = (span * (CellWidth + 3)) - 3;
            text.Append(' ').Append(Fit(content, width)).Append(" |");
            column += span;
        }

        return text.ToString();
    }

    private static (string Content, int Span) Slot(FormSectionLayout layout, int line, int column, IReadOnlySet<string> required)
    {
        var start = layout.Placements.FirstOrDefault(placement => placement.Line == line && placement.Column == column);
        if (start is not null)
        {
            return (Content(start.Cell, Name(start.Cell, required)), start.Cell.ColSpan);
        }

        var covering = layout.Placements.FirstOrDefault(placement => Covers(placement, line, column));
        return covering is null ? (string.Empty, 1) : (Content(covering.Cell, "^"), covering.Cell.ColSpan);
    }

    // Only table cells span rows; a cell that starts on the line is found as the start of its slot first.
    private static bool Covers(FormCellPlacement placement, int line, int column)
    {
        if (!placement.TakesSpace || placement.Line + placement.LineSpan <= line)
        {
            return false;
        }

        // Stryker disable once Equality : a cell that starts on this line is the start of its slot.
        var above = placement.Line < line;
        return above && placement.Column <= column && placement.Column + placement.Cell.ColSpan > column;
    }

    private static string Content(FormCell cell, string text) => cell.IsEmpty ? string.Empty : text;

}
