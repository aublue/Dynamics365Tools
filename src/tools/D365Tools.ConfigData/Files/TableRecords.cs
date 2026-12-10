// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Files;

/// <summary>Orders ids by their lower-case text, the order of the data file.</summary>
internal sealed class GuidOrder : IComparer<Guid>
{
    /// <summary>Gets the comparer.</summary>
    public static GuidOrder Instance { get; } = new();

    /// <inheritdoc/>
    public int Compare(Guid x, Guid y) => string.CompareOrdinal(x.ToString(), y.ToString());
}

/// <summary>A record of the data file.</summary>
/// <param name="Id">The record id.</param>
/// <param name="Fields">The non-empty fields besides the primary id, by name.</param>
internal sealed record DataRecord(Guid Id, IReadOnlyDictionary<string, CmtValue> Fields);

/// <summary>The records and associations of one table, ordered as the data file writes them.</summary>
internal sealed class TableRecords
{
    /// <summary>Creates the empty data of a table.</summary>
    /// <param name="table">The table.</param>
    public TableRecords(SchemaTable table)
    {
        Table = table;
        Associations = table.ManyToMany.ToDictionary(
            relationship => relationship.Name,
            _ => new SortedDictionary<Guid, SortedSet<Guid>>(GuidOrder.Instance),
            StringComparer.Ordinal);
    }

    /// <summary>Gets the table.</summary>
    public SchemaTable Table { get; }

    /// <summary>Gets the records by id.</summary>
    public SortedDictionary<Guid, DataRecord> Records { get; } = new(GuidOrder.Instance);

    /// <summary>Gets the associations: relationship, source id and target ids.</summary>
    public Dictionary<string, SortedDictionary<Guid, SortedSet<Guid>>> Associations { get; }

    /// <summary>Adds a record.</summary>
    /// <param name="record">The record.</param>
    /// <exception cref="D365Exception">The id is already used (<see cref="ConfigDataErrorKeys.DuplicateRecord"/>).</exception>
    public void Add(DataRecord record)
    {
        if (!Records.TryAdd(record.Id, record))
        {
            throw new D365Exception(ConfigDataErrorKeys.DuplicateRecord, new TranslationArgument("table", Table.Name), new TranslationArgument("row", record.Id.ToString()));
        }
    }

    /// <summary>Adds an association.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <param name="source">The id of the record of this table.</param>
    /// <param name="target">The id of the record of the other table.</param>
    public void Associate(string relationship, Guid source, Guid target)
    {
        var sources = Associations[relationship];
        if (!sources.TryGetValue(source, out var targets))
        {
            targets = new SortedSet<Guid>(GuidOrder.Instance);
            sources[source] = targets;
        }

        targets.Add(target);
    }
}
