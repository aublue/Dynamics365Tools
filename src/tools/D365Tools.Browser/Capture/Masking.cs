// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Browser.Capture;

/// <summary>
/// Marks the elements that show the values of given columns, so the screenshot paints them over: field values on forms
/// (body and header, the label stays) and the cells of grid columns (views and subgrids). The record title in the form
/// header is marked on request, because it shows the primary name.
/// </summary>
public static class Masking
{
    /// <summary>The attribute the script sets on every element to paint over.</summary>
    public const string Attribute = "data-dvt-mask";

    /// <summary>The selector of the marked elements.</summary>
    public const string MarkedSelector = "[" + Attribute + "]";

    /// <summary>The color masked elements are painted with.</summary>
    public const string Color = "#000000";

    /// <summary>
    /// Script that marks the elements; argument <c>{ columns, title }</c>, result the number of marked elements. Grid
    /// cells are matched by the horizontal position of their column header inside the same grid.
    /// </summary>
    public const string Script = """
        ({ columns, title }) => {
          let count = 0;
          const mark = (element) => { element.setAttribute('data-dvt-mask', ''); count++; };
          if (title) { document.querySelectorAll('[data-id="header_title"]').forEach(mark); }
          for (const column of columns) {
            document.querySelectorAll('[data-id^="' + column + '.fieldControl"], [data-id^="header_' + column + '.fieldControl"]').forEach(mark);
            document.querySelectorAll('.wj-header[data-id="' + column + '"]').forEach((header) => {
              const grid = header.closest('[data-id^="dataSetRoot"]') || document;
              const box = header.getBoundingClientRect();
              grid.querySelectorAll('[role="gridcell"]').forEach((cell) => {
                const cellBox = cell.getBoundingClientRect();
                if (Math.abs(cellBox.left - box.left) < 2 && Math.abs(cellBox.width - box.width) < 2) { mark(cell); }
              });
            });
          }
          return count;
        }
        """;

    /// <summary>Builds the script argument after checking the column names.</summary>
    /// <param name="columns">The logical names of the columns to mask.</param>
    /// <param name="title">Also mask the record title of a form.</param>
    /// <returns>The argument for <see cref="Script"/>.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">A column name is not a valid name.</exception>
    public static Dictionary<string, object> Argument(IEnumerable<string> columns, bool title) => new()
    {
        ["columns"] = columns.Select(column => PagePlan.CheckName("mask", column)).Distinct().ToArray(),
        ["title"] = title,
    };
}
