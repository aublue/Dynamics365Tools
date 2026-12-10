// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json;

namespace D365Tools.Alm.Locking;

/// <summary>Who holds the deployment lock and until when.</summary>
/// <param name="Owner">The owner, a name chosen by the caller (for example an agent or pipeline name).</param>
/// <param name="AcquiredOn">When the lock was taken.</param>
/// <param name="ExpiresOn">When the lock expires; an expired lock may be taken over.</param>
public sealed record LockState(string Owner, DateTimeOffset AcquiredOn, DateTimeOffset ExpiresOn)
{
    /// <summary>The owner reported for a stored value that cannot be read; such a lock counts as expired.</summary>
    public const string UnreadableOwner = "(unreadable)";

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    /// <summary>Whether the lock is expired at a time.</summary>
    /// <param name="now">The time.</param>
    /// <returns>Whether it is expired.</returns>
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresOn;

    /// <summary>The stored form: compact JSON.</summary>
    /// <returns>The JSON text.</returns>
    public string Serialize() => JsonSerializer.Serialize(this, _options);

    /// <summary>Reads the stored form; an unreadable value gives an expired lock of <see cref="UnreadableOwner"/>.</summary>
    /// <param name="value">The JSON text.</param>
    /// <returns>The state.</returns>
    public static LockState Parse(string? value)
    {
        try
        {
            var state = value is null ? null : JsonSerializer.Deserialize<LockState>(value, _options);
            return state?.Owner is { Length: > 0 } ? state : Unreadable();
        }
        catch (JsonException)
        {
            return Unreadable();
        }
    }

    private static LockState Unreadable() => new(UnreadableOwner, DateTimeOffset.MinValue, DateTimeOffset.MinValue);
}

/// <summary>A lock as stored, with the opaque version used for compare-and-swap.</summary>
/// <param name="State">The state.</param>
/// <param name="Version">The store's version of the record.</param>
public sealed record StoredLock(LockState State, string Version);

/// <summary>Storage of the deployment lock with compare-and-swap semantics; every write fails when another caller was faster.</summary>
public interface ILockStore
{
    /// <summary>Reads the lock.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The lock; <see langword="null"/> when nobody holds it.</returns>
    System.Threading.Tasks.Task<StoredLock?> ReadAsync(System.Threading.CancellationToken cancellationToken);

    /// <summary>Creates the lock when nobody holds it.</summary>
    /// <param name="state">The state.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Whether it was created; <see langword="false"/> when a lock exists.</returns>
    System.Threading.Tasks.Task<bool> TryCreateAsync(LockState state, System.Threading.CancellationToken cancellationToken);

    /// <summary>Replaces the lock when it still has the version.</summary>
    /// <param name="state">The new state.</param>
    /// <param name="version">The version that was read.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Whether it was replaced.</returns>
    System.Threading.Tasks.Task<bool> TryReplaceAsync(LockState state, string version, System.Threading.CancellationToken cancellationToken);

    /// <summary>Deletes the lock when it still has the version.</summary>
    /// <param name="version">The version that was read.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Whether it was deleted.</returns>
    System.Threading.Tasks.Task<bool> TryDeleteAsync(string version, System.Threading.CancellationToken cancellationToken);
}
