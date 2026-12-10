// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.ConfigData;

/// <summary>The kind of a planned change or difference.</summary>
public enum DataChangeKind
{
    /// <summary>A record is created.</summary>
    Create,

    /// <summary>Fields of a record are updated.</summary>
    Update,

    /// <summary>Two records are associated through a many-to-many relationship.</summary>
    Associate,

    /// <summary>An association that the data does not contain is removed.</summary>
    Disassociate,

    /// <summary>A record of the deletion list is deactivated.</summary>
    Deactivate,

    /// <summary>A record of the deletion list is deleted.</summary>
    Delete,

    /// <summary>A record in the filter scope exists only in the environment; nothing is done with it.</summary>
    Extra,
}

/// <summary>One planned change or difference.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Table">The table, or the relationship for associations.</param>
/// <param name="Row">The record id, or <c>source -&gt; target</c> for associations.</param>
/// <param name="Columns">The changed fields of an update.</param>
public sealed record DataChange(DataChangeKind Kind, string Table, string Row, IReadOnlyList<string> Columns)
{
    private static readonly string[] Verbs = ["create", "update", "associate", "disassociate", "deactivate", "delete", "extra"];

    /// <summary>Gets the text form: verb, table, row and the changed fields.</summary>
    /// <returns>The line.</returns>
    public override string ToString() =>
        $"{Verbs[(int)Kind]} {Table} {Row}" + (Columns.Count == 0 ? string.Empty : $" ({string.Join(", ", Columns)})");
}

/// <summary>Where the configuration data lives.</summary>
/// <param name="Data">A folder with <c>data_schema.xml</c> and <c>data.xml</c>, or a Configuration Migration zip.</param>
/// <param name="Schema">The schema file; default: <c>data_schema.xml</c> of the folder or zip.</param>
/// <param name="Deletions">The deletion list; default: <c>deletions.json</c> of the folder when it exists.</param>
public sealed record DataSource(string Data, string? Schema = null, string? Deletions = null);

/// <summary>The options of an import.</summary>
/// <param name="Source">Where the data lives.</param>
/// <param name="Apply">Whether to execute the plan; otherwise only the plan is returned.</param>
/// <param name="BatchSize">Requests per <c>ExecuteMultiple</c> batch (1 to 1000).</param>
/// <param name="AcquireLock">Takes the deployment lock before the first write; <see langword="null"/> for none.</param>
public sealed record ImportRequest(
    DataSource Source,
    bool Apply,
    int BatchSize,
    Func<CancellationToken, Task<IAsyncDisposable>>? AcquireLock = null);

/// <summary>The result of an import.</summary>
/// <param name="Changes">The planned or executed changes, in request order.</param>
/// <param name="Extras">Records in the filter scope that only the environment has; they are kept.</param>
/// <param name="Applied">Whether the changes were executed.</param>
/// <param name="Batches">The number of batches sent.</param>
public sealed record ImportResult(IReadOnlyList<DataChange> Changes, IReadOnlyList<DataChange> Extras, bool Applied, int Batches);

/// <summary>The result of an export, pack or unpack.</summary>
/// <param name="Changed">Whether the data file was created or changed.</param>
/// <param name="Rows">The records written, by table.</param>
public sealed record ExportResult(bool Changed, IReadOnlyDictionary<string, int> Rows);

/// <summary>The result of a diff.</summary>
/// <param name="Differences">What an import would change, and the records only the environment has.</param>
public sealed record DiffResult(IReadOnlyList<DataChange> Differences)
{
    /// <summary>Gets a value indicating whether anything differs.</summary>
    public bool HasDifferences => Differences.Count > 0;
}
