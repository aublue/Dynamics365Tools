// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class LockStateTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void IsExpired_FromTheExpiryOn()
    {
        var state = new LockState("agent-a", _at, _at.AddMinutes(15));

        Assert.IsFalse(state.IsExpired(_at.AddMinutes(15).AddTicks(-1)));
        Assert.IsTrue(state.IsExpired(_at.AddMinutes(15)));
    }

    [TestMethod]
    public void Serialize_IsCompactCamelCaseJson_AndParsesBack()
    {
        var state = new LockState("agent-a", _at, _at.AddMinutes(15));

        var text = state.Serialize();

        Assert.AreEqual("{\"owner\":\"agent-a\",\"acquiredOn\":\"2026-12-10T08:00:00+00:00\",\"expiresOn\":\"2026-12-10T08:15:00+00:00\"}", text);
        Assert.AreEqual(state, LockState.Parse(text));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("null")]
    [DataRow("{\"owner\":\"\"}")]
    [DataRow("{\"acquiredOn\":\"2026-12-10T08:00:00+00:00\"}")]
    public void Parse_UnreadableValue_IsAnExpiredLockOfAnUnknownOwner(string? value)
    {
        var state = LockState.Parse(value);

        Assert.AreEqual(new LockState("(unreadable)", DateTimeOffset.MinValue, DateTimeOffset.MinValue), state);
        Assert.IsTrue(state.IsExpired(_at));
    }
}

[TestClass]
public sealed class InMemoryLockStoreTests
{
    private static readonly LockState _a = new("a", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
    private static readonly LockState _b = new("b", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));

    [TestMethod]
    public async Task Create_OnlyWhenEmpty()
    {
        var store = new InMemoryLockStore();

        Assert.IsNull(await store.ReadAsync(CancellationToken.None));
        Assert.IsTrue(await store.TryCreateAsync(_a, CancellationToken.None));
        Assert.IsFalse(await store.TryCreateAsync(_b, CancellationToken.None));
        Assert.AreEqual(new StoredLock(_a, "1"), await store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Replace_OnlyWithTheCurrentVersion()
    {
        var store = new InMemoryLockStore();
        await store.TryCreateAsync(_a, CancellationToken.None);

        Assert.IsFalse(await store.TryReplaceAsync(_b, "0", CancellationToken.None));
        Assert.IsTrue(await store.TryReplaceAsync(_b, "1", CancellationToken.None));
        Assert.AreEqual(new StoredLock(_b, "2"), await store.ReadAsync(CancellationToken.None));
        Assert.IsFalse(await store.TryReplaceAsync(_a, "1", CancellationToken.None));
    }

    [TestMethod]
    public async Task Replace_WhenEmpty_Fails()
    {
        var store = new InMemoryLockStore();

        Assert.IsFalse(await store.TryReplaceAsync(_a, "0", CancellationToken.None));
        Assert.IsNull(await store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Delete_OnlyWithTheCurrentVersion()
    {
        var store = new InMemoryLockStore();
        await store.TryCreateAsync(_a, CancellationToken.None);

        Assert.IsFalse(await store.TryDeleteAsync("2", CancellationToken.None));
        Assert.IsNotNull(await store.ReadAsync(CancellationToken.None));
        Assert.IsTrue(await store.TryDeleteAsync("1", CancellationToken.None));
        Assert.IsNull(await store.ReadAsync(CancellationToken.None));
        Assert.IsTrue(await store.TryCreateAsync(_b, CancellationToken.None));
        Assert.AreEqual("2", (await store.ReadAsync(CancellationToken.None))!.Version);
    }
}

[TestClass]
public sealed class DeploymentLockTests
{
    private readonly FakeClock _clock = new();
    private readonly InMemoryLockStore _store = new();

    private DeploymentLock Lock() => new(_store, _clock);

    [TestMethod]
    public async Task Acquire_FreeLock_StoresOwnerAndExpiry()
    {
        var lease = await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        Assert.AreEqual("agent-a", lease.Owner);
        var stored = await _store.ReadAsync(CancellationToken.None);
        Assert.AreEqual(new LockState("agent-a", _clock.Now, _clock.Now.AddMinutes(15)), stored!.State);
    }

    [TestMethod]
    public async Task Acquire_HeldByAnother_FailsWithOwnerAndExpiry()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(14);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Lock().AcquireAsync("agent-b", TimeSpan.FromMinutes(15), CancellationToken.None));

        Assert.AreEqual("alm.lock.held", error.ErrorCode);
        Assert.AreEqual("agent-a", error.Argument("owner"));
        Assert.AreEqual("2026-12-10T08:15:00.0000000+00:00", error.Argument("expiresOn"));
        Assert.AreEqual("agent-a", (await _store.ReadAsync(CancellationToken.None))!.State.Owner);
    }

    [TestMethod]
    public async Task Acquire_BySameOwner_RenewsTheExpiry()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(10);

        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        Assert.AreEqual(_clock.Now.AddMinutes(15), (await _store.ReadAsync(CancellationToken.None))!.State.ExpiresOn);
    }

    [TestMethod]
    public async Task Acquire_ExpiredLock_IsTakenOver()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(15);

        var lease = await Lock().AcquireAsync("agent-b", TimeSpan.FromMinutes(5), CancellationToken.None);

        Assert.AreEqual("agent-b", lease.Owner);
        Assert.AreEqual(new LockState("agent-b", _clock.Now, _clock.Now.AddMinutes(5)), (await _store.ReadAsync(CancellationToken.None))!.State);
    }

    [TestMethod]
    public async Task Acquire_ConcurrentCallers_ExactlyOneWins()
    {
        var attempts = Enumerable.Range(0, 32)
            .Select(index => Task.Run(async () =>
            {
                try
                {
                    await Lock().AcquireAsync("agent-" + index, TimeSpan.FromMinutes(15), CancellationToken.None);
                    return true;
                }
                catch (D365Exception error) when (error.ErrorCode == "alm.lock.held")
                {
                    return false;
                }
            }))
            .ToArray();

        var results = await Task.WhenAll(attempts);

        Assert.AreEqual(1, results.Count(won => won));
    }

    [TestMethod]
    public async Task Acquire_ConcurrentTakeoverOfAnExpiredLock_ExactlyOneWins()
    {
        await Lock().AcquireAsync("crashed", TimeSpan.FromMinutes(1), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(2);
        var attempts = Enumerable.Range(0, 32)
            .Select(index => Task.Run(async () =>
            {
                try
                {
                    await Lock().AcquireAsync("agent-" + index, TimeSpan.FromMinutes(15), CancellationToken.None);
                    return true;
                }
                catch (D365Exception)
                {
                    return false;
                }
            }))
            .ToArray();

        var results = await Task.WhenAll(attempts);

        Assert.AreEqual(1, results.Count(won => won));
        Assert.AreNotEqual("crashed", (await _store.ReadAsync(CancellationToken.None))!.State.Owner);
    }

    [TestMethod]
    public async Task Acquire_LostCreateRace_ReportsTheWinner()
    {
        var store = Substitute.For<ILockStore>();
        var winner = new LockState("winner", _clock.Now, _clock.Now.AddMinutes(3));
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(null, new StoredLock(winner, "1"));
        store.TryCreateAsync(Arg.Any<LockState>(), Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).AcquireAsync("me", TimeSpan.FromMinutes(1), CancellationToken.None));

        Assert.AreEqual("winner", error.Argument("owner"));
        Assert.AreEqual("2026-12-10T08:03:00.0000000+00:00", error.Argument("expiresOn"));
    }

    [TestMethod]
    public async Task Acquire_LostRaceAndReleasedMeanwhile_ReportsTheFirstHolder()
    {
        var store = Substitute.For<ILockStore>();
        var first = new LockState("first", _clock.Now, _clock.Now.AddMinutes(3));
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(new StoredLock(first, "1"), (StoredLock?)null);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).AcquireAsync("me", TimeSpan.FromMinutes(1), CancellationToken.None));

        Assert.AreEqual("first", error.Argument("owner"));
        await store.DidNotReceive().TryReplaceAsync(Arg.Any<LockState>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Acquire_HolderChangedMeanwhile_ReportsTheCurrentHolder()
    {
        var store = Substitute.For<ILockStore>();
        var first = new LockState("first", _clock.Now, _clock.Now.AddMinutes(3));
        var second = new LockState("second", _clock.Now, _clock.Now.AddMinutes(9));
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(new StoredLock(first, "1"), new StoredLock(second, "2"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).AcquireAsync("me", TimeSpan.FromMinutes(1), CancellationToken.None));

        Assert.AreEqual("second", error.Argument("owner"));
    }

    [TestMethod]
    public async Task Acquire_LostRaceWithoutAnyHolder_ReportsUnknownOwnerAndNow()
    {
        var store = Substitute.For<ILockStore>();
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns((StoredLock?)null);
        store.TryCreateAsync(Arg.Any<LockState>(), Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).AcquireAsync("me", TimeSpan.FromMinutes(1), CancellationToken.None));

        Assert.AreEqual("(unreadable)", error.Argument("owner"));
        Assert.AreEqual("2026-12-10T08:00:00.0000000+00:00", error.Argument("expiresOn"));
    }

    [TestMethod]
    public async Task Acquire_ReplaceRejected_Fails()
    {
        var store = Substitute.For<ILockStore>();
        var expired = new LockState("old", _clock.Now.AddMinutes(-9), _clock.Now.AddMinutes(-1));
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(new StoredLock(expired, "7"));
        store.TryReplaceAsync(Arg.Any<LockState>(), "7", Arg.Any<CancellationToken>()).Returns(false);

        await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).AcquireAsync("me", TimeSpan.FromMinutes(1), CancellationToken.None));

        await store.Received(1).TryReplaceAsync(new LockState("me", _clock.Now, _clock.Now.AddMinutes(1)), "7", Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Lease_Dispose_ReleasesTheLock()
    {
        var lease = await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        await lease.DisposeAsync();

        Assert.IsNull(await _store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Release_WhenFree_DoesNothing() => await Lock().ReleaseAsync("agent-a", CancellationToken.None);

    [TestMethod]
    public async Task Release_ByAnotherOwner_FailsAndKeepsTheLock()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Lock().ReleaseAsync("agent-b", CancellationToken.None));

        Assert.AreEqual("alm.lock.notHeld", error.ErrorCode);
        Assert.AreEqual("agent-a", error.Argument("owner"));
        Assert.IsNotNull(await _store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Release_WhenTheDeleteLosesARace_Fails()
    {
        var store = Substitute.For<ILockStore>();
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(new StoredLock(new LockState("me", _clock.Now, _clock.Now), "3"));
        store.TryDeleteAsync("3", Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).ReleaseAsync("me", CancellationToken.None));

        Assert.AreEqual("alm.lock.notHeld", error.ErrorCode);
    }

    [TestMethod]
    public async Task ForceRelease_WithTheOwnerConfirmed_ReleasesAndReturnsTheLock()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        var released = await Lock().ForceReleaseAsync("agent-a", CancellationToken.None);

        Assert.AreEqual("agent-a", released!.Owner);
        Assert.IsNull(await _store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task ForceRelease_WithAnotherName_FailsAndKeepsTheLock()
    {
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Lock().ForceReleaseAsync("agent-b", CancellationToken.None));

        Assert.AreEqual("alm.lock.confirmationMismatch", error.ErrorCode);
        Assert.AreEqual("agent-a", error.Argument("owner"));
        Assert.IsNotNull(await _store.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task ForceRelease_WhenFree_ReturnsNull() => Assert.IsNull(await Lock().ForceReleaseAsync("agent-a", CancellationToken.None));

    [TestMethod]
    public async Task ForceRelease_WhenTheLockChangesMeanwhile_Fails()
    {
        var store = Substitute.For<ILockStore>();
        store.ReadAsync(Arg.Any<CancellationToken>()).Returns(new StoredLock(new LockState("agent-a", _clock.Now, _clock.Now), "3"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new DeploymentLock(store, _clock).ForceReleaseAsync("agent-a", CancellationToken.None));

        Assert.AreEqual("alm.lock.changed", error.ErrorCode);
        Assert.AreEqual("agent-a", error.Argument("owner"));
    }

    [TestMethod]
    public async Task Status_ReportsHolderAndExpiry()
    {
        Assert.AreEqual(new LockStatus(null, false), await Lock().StatusAsync(CancellationToken.None));
        await Lock().AcquireAsync("agent-a", TimeSpan.FromMinutes(15), CancellationToken.None);
        var held = new LockState("agent-a", _clock.Now, _clock.Now.AddMinutes(15));

        Assert.AreEqual(new LockStatus(held, false), await Lock().StatusAsync(CancellationToken.None));
        _clock.Now = _clock.Now.AddMinutes(15);
        Assert.AreEqual(new LockStatus(held, true), await Lock().StatusAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task SystemClock_IsUtcNow_AndDelays()
    {
        var clock = new SystemAlmClock();
        var before = DateTimeOffset.UtcNow;

        await clock.DelayAsync(TimeSpan.FromMilliseconds(1), CancellationToken.None);

        Assert.IsTrue(clock.Now >= before);
        Assert.AreEqual(TimeSpan.Zero, clock.Now.Offset);
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => clock.DelayAsync(TimeSpan.FromMinutes(1), new CancellationToken(canceled: true)));
    }
}
