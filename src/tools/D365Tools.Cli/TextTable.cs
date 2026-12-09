// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace D365Tools.Cli;

/// <summary>Renders rows as left-aligned columns separated by two spaces, without trailing blanks.</summary>
internal static class TextTable
{
    /// <summary>Writes a table.</summary>
    /// <param name="writer">The target.</param>
    /// <param name="header">The column titles.</param>
    /// <param name="rows">The rows; each has as many cells as there are titles.</param>
    public static void Write(TextWriter writer, IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var widths = header.Select((title, column) => Math.Max(title.Length, rows.Select(row => row[column].Length).DefaultIfEmpty(0).Max())).ToArray();
        WriteRow(writer, header, widths);
        foreach (var row in rows)
        {
            WriteRow(writer, row, widths);
        }
    }

    private static void WriteRow(TextWriter writer, IReadOnlyList<string> cells, int[] widths) =>
        writer.WriteLine(string.Join("  ", cells.Select((cell, column) => cell.PadRight(widths[column]))).TrimEnd());
}
