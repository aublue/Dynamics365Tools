// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class MetadataCacheTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);
    private static readonly IDataverseReader Reader = Substitute.For<IDataverseReader>();

    private static MetadataIndex Index(string? stamp = null) =>
        new([new TableInfo { Name = "account" }, new TableInfo { Name = "contact" }], stamp);

    private static IMetadataSource Source(params IndexLoad[] loads)
    {
        var source = Substitute.For<IMetadataSource>();
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(loads[0], loads[1..]);
        source.LoadTableAsync(default!, default!, default).ReturnsForAnyArgs(call => new TableInfo { Name = call.ArgAt<string>(1), DisplayName = "loaded" });
        source.LoadChoiceSetAsync(default!, default!, default).ReturnsForAnyArgs(call => call.ArgAt<string>(1) == "missing" ? null : new ChoiceSetInfo(call.ArgAt<string>(1), null, []));
        return source;
    }

    [TestMethod]
    public async Task Index_IsReusedUntilTheTimeToLiveHasPassed()
    {
        var first = Index("1");
        var second = Index("2");
        var source = Source(new IndexLoad(first, null), new IndexLoad(second, []));
        var time = new ManualTime();
        using var cache = new MetadataCache(source, Ttl, time);

        Assert.AreSame(first, await cache.GetIndexAsync(Reader, CancellationToken.None));
        time.Advance(Ttl - TimeSpan.FromTicks(1));
        Assert.AreSame(first, await cache.GetIndexAsync(Reader, CancellationToken.None));
        time.Advance(TimeSpan.FromTicks(1));
        Assert.AreSame(second, await cache.GetIndexAsync(Reader, CancellationToken.None));

        await source.Received(1).LoadIndexAsync(Reader, null, Arg.Any<CancellationToken>());
        await source.Received(1).LoadIndexAsync(Reader, first, Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Table_UnknownIsNull_KnownIsLoadedOnceByItsLogicalName()
    {
        var source = Source(new IndexLoad(Index(), null));
        using var cache = new MetadataCache(source, Ttl, new ManualTime());

        Assert.IsNull(await cache.GetTableAsync(Reader, "lead", CancellationToken.None));
        var table = await cache.GetTableAsync(Reader, "ACCOUNT", CancellationToken.None);
        Assert.AreSame(table, await cache.GetTableAsync(Reader, "account", CancellationToken.None));

        Assert.AreEqual(("account", "loaded"), (table!.Name, table.DisplayName));
        await source.Received(1).LoadTableAsync(Reader, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await source.Received(1).LoadIndexAsync(Reader, Arg.Any<MetadataIndex?>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Refresh_ReloadsOnlyTheTablesThatChanged()
    {
        var source = Source(new IndexLoad(Index("1"), null), new IndexLoad(Index("2"), ["Account"]));
        var time = new ManualTime();
        using var cache = new MetadataCache(source, Ttl, time);
        await cache.GetIndexAsync(Reader, CancellationToken.None);
        time.Advance(Ttl / 2);
        await cache.GetTableAsync(Reader, "account", CancellationToken.None);
        await cache.GetTableAsync(Reader, "contact", CancellationToken.None);
        await cache.GetChoiceSetAsync(Reader, "acme_priority", CancellationToken.None);

        time.Advance(Ttl / 2);
        await cache.GetTableAsync(Reader, "account", CancellationToken.None);
        await cache.GetTableAsync(Reader, "contact", CancellationToken.None);
        await cache.GetChoiceSetAsync(Reader, "acme_priority", CancellationToken.None);

        await source.Received(2).LoadTableAsync(Reader, "account", Arg.Any<CancellationToken>());
        await source.Received(1).LoadTableAsync(Reader, "contact", Arg.Any<CancellationToken>());
        await source.Received(1).LoadChoiceSetAsync(Reader, "acme_priority", Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task FullReload_DropsEveryCachedDetail()
    {
        var source = Source(new IndexLoad(Index("1"), null), new IndexLoad(Index(), null));
        var time = new ManualTime();
        using var cache = new MetadataCache(source, Ttl, time);
        await cache.GetIndexAsync(Reader, CancellationToken.None);
        time.Advance(Ttl / 2);
        await cache.GetTableAsync(Reader, "contact", CancellationToken.None);
        await cache.GetChoiceSetAsync(Reader, "acme_priority", CancellationToken.None);

        time.Advance(Ttl / 2);
        await cache.GetTableAsync(Reader, "contact", CancellationToken.None);
        await cache.GetChoiceSetAsync(Reader, "acme_priority", CancellationToken.None);

        await source.Received(2).LoadTableAsync(Reader, "contact", Arg.Any<CancellationToken>());
        await source.Received(2).LoadChoiceSetAsync(Reader, "acme_priority", Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task ChoiceSets_AreCachedIncludingMissingOnes_UntilTheyExpire()
    {
        var source = Source(new IndexLoad(Index(), null));
        var time = new ManualTime();
        using var cache = new MetadataCache(source, Ttl, time);

        var found = await cache.GetChoiceSetAsync(Reader, "acme_priority", CancellationToken.None);
        Assert.AreSame(found, await cache.GetChoiceSetAsync(Reader, "ACME_PRIORITY", CancellationToken.None));
        Assert.IsNull(await cache.GetChoiceSetAsync(Reader, "missing", CancellationToken.None));
        Assert.IsNull(await cache.GetChoiceSetAsync(Reader, "missing", CancellationToken.None));
        time.Advance(Ttl);
        await cache.GetChoiceSetAsync(Reader, "missing", CancellationToken.None);

        await source.Received(1).LoadChoiceSetAsync(Reader, "acme_priority", Arg.Any<CancellationToken>());
        await source.Received(2).LoadChoiceSetAsync(Reader, "missing", Arg.Any<CancellationToken>());
        await source.DidNotReceiveWithAnyArgs().LoadIndexAsync(default!, default, default);
    }

    [TestMethod]
    public async Task Disk_SeedsTheFirstLoadAndReceivesEveryLoad()
    {
        var directory = Directory.CreateTempSubdirectory("d365tools-mcp-cache-");
        try
        {
            var disk = new MetadataDiskStore(directory.FullName, "dev", new Uri("https://example.invalid/"));
            disk.Write(Index("stored"));
            var source = Source(new IndexLoad(Index("fresh"), []), new IndexLoad(Index("next"), []));
            var time = new ManualTime();
            using var cache = new MetadataCache(source, Ttl, time, disk);

            await cache.GetIndexAsync(Reader, CancellationToken.None);

            await source.Received(1).LoadIndexAsync(Reader, Arg.Is<MetadataIndex?>(index => index!.VersionStamp == "stored"), Arg.Any<CancellationToken>());
            Assert.AreEqual("fresh", disk.Read()!.VersionStamp);
            disk.Write(Index("changed on disk"));
            time.Advance(Ttl);
            await cache.GetIndexAsync(Reader, CancellationToken.None);
            await source.Received(1).LoadIndexAsync(Reader, Arg.Is<MetadataIndex?>(index => index!.VersionStamp == "fresh"), Arg.Any<CancellationToken>());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task Cancellation_IsHonouredWhileWaiting()
    {
        using var cache = new MetadataCache(Source(new IndexLoad(Index(), null)), Ttl, new ManualTime());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.GetIndexAsync(Reader, cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.GetTableAsync(Reader, "account", cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.GetChoiceSetAsync(Reader, "x", cancelled.Token));
    }

    [TestMethod]
    public async Task Gate_IsReleasedWhenALoadFails()
    {
        var source = Substitute.For<IMetadataSource>();
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(
            _ => Task.FromException<IndexLoad>(new IOException("first")),
            _ => Task.FromResult(new IndexLoad(Index(), null)));
        source.LoadChoiceSetAsync(default!, default!, default).ReturnsForAnyArgs(
            _ => Task.FromException<ChoiceSetInfo?>(new IOException("choice")),
            _ => Task.FromResult<ChoiceSetInfo?>(null));
        source.LoadTableAsync(default!, default!, default).ReturnsForAnyArgs(
            _ => Task.FromException<TableInfo>(new IOException("table")),
            _ => Task.FromResult(new TableInfo { Name = "account" }));
        using var cache = new MetadataCache(source, Ttl, new ManualTime());

        await Assert.ThrowsExactlyAsync<IOException>(() => cache.GetIndexAsync(Reader, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<IOException>(() => cache.GetChoiceSetAsync(Reader, "x", CancellationToken.None));
        await Assert.ThrowsExactlyAsync<IOException>(() => cache.GetTableAsync(Reader, "account", CancellationToken.None));

        Assert.AreEqual(2, (await cache.GetIndexAsync(Reader, CancellationToken.None)).Tables.Count);
        Assert.IsNull(await cache.GetChoiceSetAsync(Reader, "x", CancellationToken.None));
        Assert.IsNotNull(await cache.GetTableAsync(Reader, "account", CancellationToken.None));
    }

    [TestMethod]
    public void Constructor_RejectsNulls()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataCache(null!, Ttl, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataCache(Substitute.For<IMetadataSource>(), Ttl, null!));
    }

    [TestMethod]
    public void Model_FindsTablesAndColumnsIgnoringCase()
    {
        var table = new TableInfo { Name = "account", Columns = [new ColumnInfo { Name = "name", Type = "string" }] };
        var index = new MetadataIndex([table, new TableInfo { Name = "contact" }], "7");

        Assert.AreSame(table, index.Table("Account"));
        Assert.AreEqual("name", table.Column("NAME")!.Name);
        Assert.IsNull(table.Column("other"));
        CollectionAssert.AreEqual(new[] { "account", "contact" }, index.Tables.Select(entry => entry.Name).ToArray());
    }
}
