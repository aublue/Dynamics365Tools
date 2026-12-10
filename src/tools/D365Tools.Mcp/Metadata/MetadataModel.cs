// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Mcp.Metadata;

/// <summary>One value of a choice column.</summary>
/// <param name="Value">The stored value.</param>
/// <param name="Label">The label in the server language, if there is one.</param>
internal sealed record ChoiceOption(int Value, string? Label);

/// <summary>A global choice (option set).</summary>
/// <param name="Name">The name.</param>
/// <param name="DisplayName">The display name, if there is one.</param>
/// <param name="Options">The values.</param>
internal sealed record ChoiceSetInfo(string Name, string? DisplayName, IReadOnlyList<ChoiceOption> Options);

/// <summary>An alternate key.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="Columns">The key columns in key order.</param>
internal sealed record KeyInfo(string Name, IReadOnlyList<string> Columns);

/// <summary>A relationship as seen from one table.</summary>
/// <param name="Name">The schema name.</param>
/// <param name="Kind"><c>oneToMany</c>, <c>manyToOne</c> or <c>manyToMany</c>.</param>
/// <param name="Table">The table on the other side.</param>
/// <param name="Column">The lookup column (on the other table for one-to-many, on this table for many-to-one).</param>
internal sealed record RelationshipInfo(string Name, string Kind, string Table, string? Column);

/// <summary>
/// A column. <see cref="Type"/> uses the type names of the metadata snapshot format (<c>string</c>,
/// <c>picklist</c>, <c>lookup</c> ...); live-only types keep their Dataverse name in camel case.
/// </summary>
internal sealed record ColumnInfo
{
    /// <summary>Gets the logical name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the type name.</summary>
    public required string Type { get; init; }

    /// <summary>Gets the display name, if there is one.</summary>
    public string? DisplayName { get; init; }

    /// <summary>Gets the required level (<c>applicationRequired</c> ...), or null when the column is optional.</summary>
    public string? Required { get; init; }

    /// <summary>Gets a value indicating whether the column can neither be set on create nor on update.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Gets a value indicating whether the column cannot be set when a record is created.</summary>
    public bool NoCreate { get; init; }

    /// <summary>Gets a value indicating whether the column cannot be changed on an existing record.</summary>
    public bool NoUpdate { get; init; }

    /// <summary>Gets the tables a lookup column can reference.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the name of the global choice a choice column uses.</summary>
    public string? OptionSet { get; init; }

    /// <summary>Gets the values of a choice column, when they are known.</summary>
    public IReadOnlyList<ChoiceOption>? Options { get; init; }

    /// <summary>Gets the metadata id (live metadata only; used to apply deletions).</summary>
    public Guid? Id { get; init; }
}

/// <summary>A table. Index entries carry only names and column types; detail entries carry everything.</summary>
internal sealed record TableInfo
{
    /// <summary>Gets the logical name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the display name, if there is one.</summary>
    public string? DisplayName { get; init; }

    /// <summary>Gets the entity set name of the Web API.</summary>
    public string? EntitySet { get; init; }

    /// <summary>Gets the primary key column.</summary>
    public string? PrimaryId { get; init; }

    /// <summary>Gets the primary name column.</summary>
    public string? PrimaryName { get; init; }

    /// <summary>Gets the columns, ordered by logical name.</summary>
    public IReadOnlyList<ColumnInfo> Columns { get; init; } = [];

    /// <summary>Gets the alternate keys.</summary>
    public IReadOnlyList<KeyInfo> Keys { get; init; } = [];

    /// <summary>Gets the relationships.</summary>
    public IReadOnlyList<RelationshipInfo> Relationships { get; init; } = [];

    /// <summary>Gets the metadata id (live metadata only; used to apply deletions).</summary>
    public Guid? Id { get; init; }

    /// <summary>Finds a column by logical name (case-insensitive, like Dataverse).</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The column, or null.</returns>
    public ColumnInfo? Column(string name) =>
        Columns.FirstOrDefault(column => string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>All tables with their columns, plus the version stamp that allows a delta refresh of live metadata.</summary>
internal sealed class MetadataIndex
{
    private readonly Dictionary<string, TableInfo> _tables;

    /// <summary>Creates the index.</summary>
    /// <param name="tables">The tables.</param>
    /// <param name="versionStamp">The server version stamp, or null for snapshots.</param>
    public MetadataIndex(IEnumerable<TableInfo> tables, string? versionStamp)
    {
        _tables = tables.ToDictionary(table => table.Name, StringComparer.OrdinalIgnoreCase);
        Tables = [.. _tables.Values.OrderBy(table => table.Name, StringComparer.Ordinal)];
        VersionStamp = versionStamp;
    }

    /// <summary>Gets the tables, ordered by logical name.</summary>
    public IReadOnlyList<TableInfo> Tables { get; }

    /// <summary>Gets the server version stamp of the last load.</summary>
    public string? VersionStamp { get; }

    /// <summary>Finds a table (case-insensitive).</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The table, or null.</returns>
    public TableInfo? Table(string name) => _tables.GetValueOrDefault(name);
}

/// <summary>The result of loading the index.</summary>
/// <param name="Index">The complete index after the load.</param>
/// <param name="ChangedTables">
/// Tables whose metadata changed since the previous index; null after a full load, when every cached detail is stale.
/// </param>
internal sealed record IndexLoad(MetadataIndex Index, IReadOnlyCollection<string>? ChangedTables);
