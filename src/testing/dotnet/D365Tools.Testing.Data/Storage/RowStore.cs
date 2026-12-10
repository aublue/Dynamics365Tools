// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Storage;

/// <summary>
/// The rows per table in insertion order. Stored rows are never changed in place: writes replace them, so a snapshot
/// only needs to copy the dictionaries.
/// </summary>
internal sealed class RowStore
{
    private Dictionary<string, Dictionary<Guid, StoredRow>> _tables = new(StringComparer.Ordinal);
    private long _sequence;

    public Entity? Find(string table, Guid id)
    {
        return _tables.TryGetValue(table, out var rows) && rows.TryGetValue(id, out var row) ? row.Entity : null;
    }

    public IEnumerable<Entity> Rows(string table)
    {
        return _tables.TryGetValue(table, out var rows)
            ? rows.Values.OrderBy(row => row.Sequence).Select(row => row.Entity).ToList()
            : [];
    }

    public void Insert(Entity row)
    {
        _sequence++;
        Table(row.LogicalName)[row.Id] = new StoredRow(_sequence, row);
    }

    public void Replace(Entity row)
    {
        var rows = Table(row.LogicalName);
        rows[row.Id] = new StoredRow(rows[row.Id].Sequence, row);
    }

    public void Remove(string table, Guid id)
    {
        _tables[table].Remove(id);
    }

    public Dictionary<string, Dictionary<Guid, StoredRow>> Snapshot()
    {
        return _tables.ToDictionary(pair => pair.Key, pair => new Dictionary<Guid, StoredRow>(pair.Value), StringComparer.Ordinal);
    }

    public void Restore(Dictionary<string, Dictionary<Guid, StoredRow>> snapshot)
    {
        _tables = snapshot;
    }

    private Dictionary<Guid, StoredRow> Table(string table)
    {
        if (!_tables.TryGetValue(table, out var rows))
        {
            rows = [];
            _tables[table] = rows;
        }

        return rows;
    }

    internal sealed class StoredRow(long sequence, Entity entity)
    {
        public long Sequence { get; } = sequence;

        public Entity Entity { get; } = entity;
    }
}
