// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Packaging;
using Microsoft.PowerPlatform.Dataverse.Client;
using NSubstitute;

namespace D365Tools.Alm.Tests.TestSupport;

/// <summary>An <see cref="AlmService"/> with a substituted service and packager, an in-memory lock and a fake clock.</summary>
internal sealed class AlmHarness : IDisposable
{
    public AlmHarness(ImportPolling? polling = null)
    {
        Locks.Create(Service, Arg.Any<string>()).Returns(Store);
        Alm = new AlmService(Packager, Locks, Clock, polling ?? new ImportPolling(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(30)));
    }

    public IOrganizationServiceAsync2 Service { get; } = Crm.Service();

    public ISolutionPackager Packager { get; } = Substitute.For<ISolutionPackager>();

    public ILockStoreFactory Locks { get; } = Substitute.For<ILockStoreFactory>();

    public InMemoryLockStore Store { get; } = new();

    public FakeClock Clock { get; } = new();

    public AlmService Alm { get; }

    public TempDir Dir { get; } = new();

    public static LockRequest Lock(string owner = "agent-a") => new(owner, TimeSpan.FromMinutes(15), "dvt_DeploymentLock");

    public LockState? Holder() => Store.ReadAsync(CancellationToken.None).GetAwaiter().GetResult()?.State;

    public void Dispose() => Dir.Dispose();
}
