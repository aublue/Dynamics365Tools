// SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Alm.Locking;

/// <summary>A thread-safe <see cref="ILockStore"/> in memory, for tests and single-process use.</summary>
public sealed class InMemoryLockStore : ILockStore
{
    private readonly Lock _gate = new();
    private StoredLock? _current;
    private long _version;

    /// <inheritdoc/>
    public Task<StoredLock?> ReadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_current);
        }
    }

    /// <inheritdoc/>
    public Task<bool> TryCreateAsync(LockState state, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_current is null && Store(state));
        }
    }

    /// <inheritdoc/>
    public Task<bool> TryReplaceAsync(LockState state, string version, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_current?.Version == version && Store(state));
        }
    }

    /// <inheritdoc/>
    public Task<bool> TryDeleteAsync(string version, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var matches = _current?.Version == version;
            _current = matches ? null : _current;
            return Task.FromResult(matches);
        }
    }

    private bool Store(LockState state)
    {
        _version++;
        _current = new StoredLock(state, _version.ToString(CultureInfo.InvariantCulture));
        return true;
    }
}
