// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.ConfigData;

namespace D365Tools.Cli;

/// <summary>One change of a data import or diff in JSON.</summary>
/// <param name="Kind">The kind: <c>create</c>, <c>update</c>, <c>associate</c>, <c>disassociate</c>, <c>deactivate</c>, <c>delete</c> or <c>extra</c>.</param>
/// <param name="Table">The table, or the relationship for associations.</param>
/// <param name="Row">The record id, or <c>source -&gt; target</c> for associations.</param>
/// <param name="Columns">The changed fields of an update.</param>
internal sealed record DataChangeView(string Kind, string Table, string Row, IReadOnlyList<string> Columns)
{
    /// <summary>Creates the views.</summary>
    /// <param name="changes">The changes.</param>
    /// <returns>The views.</returns>
    public static List<DataChangeView> From(IEnumerable<DataChange> changes) =>
        changes.Select(change => new DataChangeView(CliJson.Name(change.Kind), change.Table, change.Row, change.Columns)).ToList();

    /// <summary>Gets the text form: kind, table, row and the changed fields.</summary>
    /// <returns>The line.</returns>
    public string Line() => $"{Kind} {Table} {Row}" + (Columns.Count == 0 ? string.Empty : $" ({string.Join(", ", Columns)})");
}

/// <summary>Result of <c>data export</c> and <c>data convert</c>.</summary>
/// <param name="Changed">Whether the data file was created or changed.</param>
/// <param name="Rows">The records written, by table.</param>
internal sealed record DataExportDocument(bool Changed, IReadOnlyDictionary<string, int> Rows)
{
    /// <summary>Creates the document.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The document.</returns>
    public static DataExportDocument From(ExportResult result) => new(result.Changed, result.Rows);

    /// <summary>Writes whether the data changed and a summary.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer) =>
        writer.WriteLine($"{(Changed ? "changed" : "unchanged")} data.xml: {Rows.Values.Sum()} record(s) in {Rows.Count} table(s)");
}

/// <summary>Result of <c>data import</c>.</summary>
/// <param name="Changes">The planned or executed changes.</param>
/// <param name="Extras">Records in the filter scope that only the environment has; they are kept.</param>
/// <param name="Applied">Whether the changes were executed.</param>
/// <param name="Batches">The number of batches sent.</param>
internal sealed record DataImportDocument(IReadOnlyList<DataChangeView> Changes, IReadOnlyList<DataChangeView> Extras, bool Applied, int Batches)
{
    /// <summary>Creates the document.</summary>
    /// <param name="result">The import result.</param>
    /// <returns>The document.</returns>
    public static DataImportDocument From(ImportResult result) =>
        new(DataChangeView.From(result.Changes), DataChangeView.From(result.Extras), result.Applied, result.Batches);

    /// <summary>Writes one line per change and per extra record, then a summary.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer)
    {
        Changes.Concat(Extras).ToList().ForEach(change => writer.WriteLine(change.Line()));
        writer.WriteLine(Changes.Count == 0 ? "no changes" : Applied ? $"{Changes.Count} change(s) applied in {Batches} batch(es)" : $"{Changes.Count} change(s); run with --apply to execute");
        if (Extras.Count > 0)
        {
            writer.WriteLine($"{Extras.Count} record(s) only in the environment are kept; export them or add them to the deletion list");
        }
    }
}

/// <summary>Result of <c>data diff</c>.</summary>
/// <param name="Different">Whether anything differs.</param>
/// <param name="Differences">What an import would change, and the records only the environment has.</param>
internal sealed record DataDiffDocument(bool Different, IReadOnlyList<DataChangeView> Differences)
{
    /// <summary>Creates the document.</summary>
    /// <param name="result">The diff result.</param>
    /// <returns>The document.</returns>
    public static DataDiffDocument From(DiffResult result) => new(result.HasDifferences, DataChangeView.From(result.Differences));

    /// <summary>Writes the differences.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer)
    {
        Differences.ToList().ForEach(change => writer.WriteLine(change.Line()));
        writer.WriteLine(Different ? $"{Differences.Count} difference(s) between the repository and the environment" : "no differences");
    }
}
