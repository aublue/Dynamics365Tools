// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm.Locking;

/// <summary>What a caller needs to take the deployment lock.</summary>
/// <param name="Owner">The owner name.</param>
/// <param name="Duration">How long the lock lives without being released (time to live).</param>
/// <param name="VariableName">The schema name of the environment variable that stores the lock.</param>
public sealed record LockRequest(string Owner, TimeSpan Duration, string VariableName);

/// <summary>
/// The deployment lock of a shared Dev environment: one owner at a time, with a time to live so that a crashed
/// caller does not block the environment forever. Built on the compare-and-swap writes of an <see cref="ILockStore"/>.
/// </summary>
public sealed class DeploymentLock
{
    private readonly ILockStore _store;
    private readonly IAlmClock _clock;

    /// <summary>Creates the lock.</summary>
    /// <param name="store">The storage.</param>
    /// <param name="clock">The clock.</param>
    public DeploymentLock(ILockStore store, IAlmClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Takes the lock: when it is free, expired, or already held by the same owner (which renews it).</summary>
    /// <param name="owner">The owner.</param>
    /// <param name="duration">The time to live.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The lease; disposing it releases the lock.</returns>
    /// <exception cref="D365Exception">Another owner holds the lock (<see cref="AlmErrorKeys.LockHeld"/>).</exception>
    public async Task<LockLease> AcquireAsync(string owner, TimeSpan duration, CancellationToken cancellationToken)
    {
        var now = _clock.Now;
        var state = new LockState(owner, now, now + duration);
        var current = await _store.ReadAsync(cancellationToken);
        var acquired = current is null
            ? await _store.TryCreateAsync(state, cancellationToken)
            : CanTakeOver(current.State, owner, now) && await _store.TryReplaceAsync(state, current.Version, cancellationToken);
        if (acquired)
        {
            return new LockLease(this, owner);
        }

        throw Held((await _store.ReadAsync(cancellationToken))?.State ?? current?.State, now);
    }

    /// <summary>Releases the lock of an owner; nothing happens when nobody holds it.</summary>
    /// <param name="owner">The owner.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the lock is released.</returns>
    /// <exception cref="D365Exception">Another owner holds the lock (<see cref="AlmErrorKeys.LockNotHeld"/>).</exception>
    public async Task ReleaseAsync(string owner, CancellationToken cancellationToken)
    {
        var current = await _store.ReadAsync(cancellationToken);
        if (current is null)
        {
            return;
        }

        if (current.State.Owner != owner || !await _store.TryDeleteAsync(current.Version, cancellationToken))
        {
            throw new D365Exception(AlmErrorKeys.LockNotHeld, new TranslationArgument("owner", current.State.Owner));
        }
    }

    /// <summary>Releases the lock of any owner; the caller confirms by naming the current owner.</summary>
    /// <param name="confirmOwner">The owner the caller expects.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The released lock; <see langword="null"/> when nobody held it.</returns>
    /// <exception cref="D365Exception">The confirmation names another owner, or the lock changed meanwhile.</exception>
    public async Task<LockState?> ForceReleaseAsync(string confirmOwner, CancellationToken cancellationToken)
    {
        var current = await _store.ReadAsync(cancellationToken);
        if (current is null)
        {
            return null;
        }

        var owner = new TranslationArgument("owner", current.State.Owner);
        if (current.State.Owner != confirmOwner)
        {
            throw new D365Exception(AlmErrorKeys.LockConfirmationMismatch, owner);
        }

        return await _store.TryDeleteAsync(current.Version, cancellationToken)
            ? current.State
            : throw new D365Exception(AlmErrorKeys.LockChanged, owner);
    }

    /// <summary>Reads the lock.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The status.</returns>
    public async Task<LockStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var current = await _store.ReadAsync(cancellationToken);
        return new LockStatus(current?.State, current is not null && current.State.IsExpired(_clock.Now));
    }

    private static D365Exception Held(LockState? holder, DateTimeOffset now) =>
        new(
            AlmErrorKeys.LockHeld,
            new TranslationArgument("owner", holder?.Owner ?? LockState.UnreadableOwner),
            new TranslationArgument("expiresOn", (holder?.ExpiresOn ?? now).ToString("O", CultureInfo.InvariantCulture)));

    private static bool CanTakeOver(LockState current, string owner, DateTimeOffset now) =>
        current.Owner == owner || current.IsExpired(now);
}

/// <summary>The state of the lock.</summary>
/// <param name="Holder">The holder; <see langword="null"/> when free.</param>
/// <param name="Expired">Whether the held lock is expired and may be taken over.</param>
public sealed record LockStatus(LockState? Holder, bool Expired);

/// <summary>A held lock; disposing it releases the lock.</summary>
public sealed class LockLease : IAsyncDisposable
{
    private readonly DeploymentLock _lock;

    internal LockLease(DeploymentLock deploymentLock, string owner)
    {
        _lock = deploymentLock;
        Owner = owner;
    }

    /// <summary>Gets the owner.</summary>
    public string Owner { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await _lock.ReleaseAsync(Owner, CancellationToken.None);
}
