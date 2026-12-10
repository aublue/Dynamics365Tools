// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Caches the metadata of one connection profile for the lifetime of the server process. The index and every
/// loaded table description or global choice are used until the time to live has passed; then the index is
/// refreshed (by delta for live metadata) and only the tables it reports as changed are loaded again. The index can
/// additionally be kept on disk, so a new process starts with a delta instead of a full load.
/// </summary>
internal sealed class MetadataCache : IDisposable
{
    private readonly IMetadataSource _source;
    private readonly TimeSpan _ttl;
    private readonly TimeProvider _time;
    private readonly MetadataDiskStore? _disk;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, Cached<TableInfo>> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Cached<ChoiceSetInfo?>> _choices = new(StringComparer.OrdinalIgnoreCase);
    private Cached<MetadataIndex>? _index;

    public MetadataCache(IMetadataSource source, TimeSpan ttl, TimeProvider time, MetadataDiskStore? disk = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _ttl = ttl;
        _disk = disk;
    }

    /// <summary>Returns the index, refreshing it when it is older than the time to live.</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The index.</returns>
    public async Task<MetadataIndex> GetIndexAsync(IDataverseReader reader, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await IndexAsync(reader, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Returns the full description of a table.</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="table">The logical name (case-insensitive).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The table, or null when the index does not know it.</returns>
    public async Task<TableInfo?> GetTableAsync(IDataverseReader reader, string table, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var entry = (await IndexAsync(reader, cancellationToken)).Table(table);
            if (entry is null)
            {
                return null;
            }

            if (!Fresh(_tables.GetValueOrDefault(entry.Name), out var cached))
            {
                cached = await _source.LoadTableAsync(reader, entry.Name, cancellationToken);
                _tables[entry.Name] = new Cached<TableInfo>(cached, Expiry());
            }

            return cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Returns a global choice.</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="name">The name of the choice.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The choice, or null when it does not exist.</returns>
    public async Task<ChoiceSetInfo?> GetChoiceSetAsync(IDataverseReader reader, string name, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!Fresh(_choices.GetValueOrDefault(name), out var cached))
            {
                cached = await _source.LoadChoiceSetAsync(reader, name, cancellationToken);
                _choices[name] = new Cached<ChoiceSetInfo?>(cached, Expiry());
            }

            return cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<MetadataIndex> IndexAsync(IDataverseReader reader, CancellationToken cancellationToken)
    {
        if (Fresh(_index, out var index))
        {
            return index;
        }

        var load = await _source.LoadIndexAsync(reader, _index?.Value ?? _disk?.Read(), cancellationToken);
        Invalidate(load.ChangedTables);
        _index = new Cached<MetadataIndex>(load.Index, Expiry());
        _disk?.Write(load.Index);
        return load.Index;
    }

    private void Invalidate(IReadOnlyCollection<string>? changedTables)
    {
        if (changedTables is null)
        {
            _tables.Clear();
            _choices.Clear();
            return;
        }

        foreach (var table in changedTables)
        {
            _tables.Remove(table);
        }
    }

    private bool Fresh<T>(Cached<T>? entry, out T value)
    {
        value = entry is null ? default! : entry.Value;
        return entry is not null && _time.GetUtcNow() < entry.Expires;
    }

    private DateTimeOffset Expiry() => _time.GetUtcNow() + _ttl;

    private sealed record Cached<T>(T Value, DateTimeOffset Expires);
}
