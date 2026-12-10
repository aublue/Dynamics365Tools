// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class MetadataSetupTests
{
    private static readonly ConnectionProfile Profile = new()
    {
        Name = "dev",
        EnvironmentUrl = new Uri("https://example.invalid/"),
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode, ClientId = "client" },
    };

    private static IDataverseReader LiveReader()
    {
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(default!, default).ReturnsForAnyArgs(SdkMetadata.Response(("ServerVersionStamp", "s1")));
        return reader;
    }

    [TestMethod]
    public async Task Snapshot_IsReadWithoutRoundtrips()
    {
        var reader = Substitute.For<IDataverseReader>();
        using var cache = MetadataSetup.Create(Fixtures.Settings() with { MetadataSnapshot = Fixtures.SnapshotFolder }, Profile, null, TimeProvider.System);

        Assert.AreEqual(3, (await cache.GetIndexAsync(reader, CancellationToken.None)).Tables.Count);
        Assert.AreEqual(0, reader.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Live_UsesTheDiskCacheOnlyWhenSwitchedOnAndADirectoryIsKnown()
    {
        var directory = Directory.CreateTempSubdirectory("d365tools-mcp-setup-");
        try
        {
            var file = new MetadataDiskStore(directory.FullName, Profile.Name, Profile.EnvironmentUrl).FilePath;
            var settings = Fixtures.Settings();

            await Load(MetadataSetup.Create(settings, Profile, directory.FullName, TimeProvider.System));
            Assert.IsFalse(File.Exists(file));
            await Load(MetadataSetup.Create(settings with { MetadataDiskCache = true }, Profile, null, TimeProvider.System));
            Assert.IsFalse(File.Exists(file));
            await Load(MetadataSetup.Create(settings with { MetadataDiskCache = true }, Profile, directory.FullName, TimeProvider.System));
            Assert.IsTrue(File.Exists(file));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task TimeToLive_ComesFromTheSettings()
    {
        var time = new ManualTime();
        var reader = LiveReader();
        using var cache = MetadataSetup.Create(Fixtures.Settings() with { MetadataTtl = 60 }, Profile, null, time);

        await cache.GetIndexAsync(reader, CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(59));
        await cache.GetIndexAsync(reader, CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(1));
        await cache.GetIndexAsync(reader, CancellationToken.None);

        await reader.ReceivedWithAnyArgs(2).RetrieveMetadataChangesAsync(default!, default);
    }

    private static async Task Load(MetadataCache cache)
    {
        using (cache)
        {
            await cache.GetIndexAsync(LiveReader(), CancellationToken.None);
        }
    }
}
