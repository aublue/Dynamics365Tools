// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO.Pipelines;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Hosting;

/// <summary>The per-caller server state of the hosted server, driven through the SDK client over in-memory pipes.</summary>
[TestClass]
public sealed class SharedServerTests
{
    private const string RecordId = "00000000-0000-0000-0000-0000000000a1";

    private static readonly ConnectionProfile Profile = new()
    {
        Name = "hosted",
        EnvironmentUrl = new Uri("https://example.invalid/"),
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.ManagedIdentity },
    };

    private static McpSettings Settings(bool allowWrite = false) =>
        new() { ProfileName = "hosted", AllowWrite = allowWrite, MetadataSnapshot = Fixtures.SnapshotFolder };

    private static SharedServer Create(IOrganizationServiceAsync2 service, IAuditSink audit, bool allowWrite = false, int maxCallers = SharedServer.DefaultMaxCallers) =>
        new(
            Settings(allowWrite),
            Fixtures.Connection(service, canWrite: allowWrite),
            Fixtures.SnapshotMetadata(),
            audit,
            NullLogger.Instance,
            "example.invalid",
            TimeProvider.System,
            maxCallers);

    private static async Task<T> WithClient<T>(SharedServer shared, string caller, bool mayWrite, Func<McpClient, Task<T>> use, McpClientOptions? clientOptions = null)
    {
        var options = new McpServerOptions();
        shared.Configure(options, caller, mayWrite);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var transport = new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream(), "test", NullLoggerFactory.Instance);
        await using var server = McpServer.Create(transport, options, NullLoggerFactory.Instance);
        using var stop = new CancellationTokenSource();
        var run = server.RunAsync(stop.Token);
        T result;
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), clientOptions))
        {
            result = await use(client);
        }

        await toServer.Writer.CompleteAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(30));
        return result;
    }

    private static Task<List<string>> ToolNames(SharedServer shared, string caller, bool mayWrite) =>
        WithClient(shared, caller, mayWrite, async client => (await client.ListToolsAsync()).Select(tool => tool.Name).ToList());

    private static IOrganizationServiceAsync2 WhoAmIService()
    {
        var service = Fixtures.Service();
        var response = new WhoAmIResponse();
        response.Results["UserId"] = Guid.Parse("00000000-0000-0000-0000-000000000001");
        response.Results["BusinessUnitId"] = Guid.Parse("00000000-0000-0000-0000-000000000002");
        response.Results["OrganizationId"] = Guid.Parse("00000000-0000-0000-0000-000000000003");
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(response);
        return service;
    }

    [TestMethod]
    public async Task Configure_StampsTheCallerOnEveryAuditEntry()
    {
        var audit = Substitute.For<IAuditSink>();
        using var shared = Create(WhoAmIService(), audit);

        var info = await WithClient(shared, "caller-a", false, async client =>
        {
            await client.CallToolAsync("whoami");
            return client.ServerInfo!;
        });

        Assert.AreEqual(DataverseMcpServer.Name, info.Name);
        audit.Received(1).Write(Arg.Is<AuditEntry>(entry => entry.Tool == "whoami" && entry.Caller == "caller-a" && entry.Profile == "dev"));
    }

    [TestMethod]
    public async Task Configure_OffersWriteTools_OnlyWhenTheSettingsAndTheCallerAllowThem()
    {
        using var writable = Create(Fixtures.Service(), Substitute.For<IAuditSink>(), allowWrite: true);
        using var readOnly = Create(Fixtures.Service(), Substitute.For<IAuditSink>());

        CollectionAssert.Contains(await ToolNames(writable, "writer", true), "create");
        CollectionAssert.DoesNotContain(await ToolNames(writable, "reader", false), "create");
        CollectionAssert.DoesNotContain(await ToolNames(readOnly, "writer", true), "create");
        CollectionAssert.Contains(await ToolNames(readOnly, "writer", true), "whoami");
    }

    [TestMethod]
    public async Task Writes_UseTheTokenFlow_EvenForClientsWithElicitation()
    {
        var service = Fixtures.Service();
        service.RetrieveAsync("account", Guid.Parse(RecordId), Arg.Any<Microsoft.Xrm.Sdk.Query.ColumnSet>(), Arg.Any<CancellationToken>())
            .Returns(new Entity("account", Guid.Parse(RecordId)) { ["name"] = "Contoso" });
        var audit = Substitute.For<IAuditSink>();
        using var shared = Create(service, audit, allowWrite: true);
        var asked = false;
        var clientOptions = new McpClientOptions
        {
            Handlers = new McpClientHandlers
            {
                ElicitationHandler = (_, _) =>
                {
                    asked = true;
                    return ValueTask.FromResult(new ElicitResult { Action = "accept" });
                },
            },
        };

        var status = await WithClient(shared, "writer", true, async client =>
        {
            var result = await client.CallToolAsync("delete", new Dictionary<string, object?> { ["table"] = "account", ["id"] = RecordId });
            return JsonNode.Parse(((TextContentBlock)result.Content.Single()).Text)!["status"]!.GetValue<string>();
        }, clientOptions);

        Assert.AreEqual("confirmationRequired", status);
        Assert.IsFalse(asked);
        await service.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        audit.Received(1).Write(Arg.Is<AuditEntry>(entry => entry.Stage == "preview" && entry.Caller == "writer"));
    }

    [TestMethod]
    public void Configure_KeepsOneStatePerCallerAndPermission_AndResetsAtTheLimit()
    {
        using var shared = Create(Fixtures.Service(), Substitute.For<IAuditSink>(), maxCallers: 3);

        shared.Configure(new McpServerOptions(), "a", false);
        shared.Configure(new McpServerOptions(), "a", false);
        Assert.AreEqual(1, shared.CallerCount);
        shared.Configure(new McpServerOptions(), "a", true);
        shared.Configure(new McpServerOptions(), "b", false);
        Assert.AreEqual(3, shared.CallerCount);

        shared.Configure(new McpServerOptions(), "c", false);

        Assert.AreEqual(1, shared.CallerCount);
    }

    [TestMethod]
    public void Configure_FillsTheOptions()
    {
        using var shared = Create(Fixtures.Service(), Substitute.For<IAuditSink>());
        var options = new McpServerOptions();

        shared.Configure(options, "a", false);

        Assert.AreEqual(DataverseMcpServer.Name, options.ServerInfo!.Name);
        Assert.AreEqual(DataverseMcpServer.Instructions, options.ServerInstructions);
        Assert.IsNotNull(options.Handlers.CallToolHandler);
    }

    [TestMethod]
    public void Create_UsesTheProfileAndDisposeReleasesTheConnection()
    {
        var service = Substitute.For<IOrganizationServiceAsync2, IDisposable>();
        var shared = SharedServer.Create(Settings(), Profile, Fixtures.Connection(service), Substitute.For<IAuditSink>(), NullLogger.Instance, TimeProvider.System);

        shared.Configure(new McpServerOptions(), "a", false);
        shared.Dispose();

        ((IDisposable)service).Received(1).Dispose();
    }

    [TestMethod]
    public async Task Dispose_ReleasesTheMetadataCache()
    {
        var metadata = Fixtures.SnapshotMetadata();
        var shared = new SharedServer(
            Settings(), Fixtures.Connection(Fixtures.Service()), metadata, Substitute.For<IAuditSink>(), NullLogger.Instance, "e", TimeProvider.System);

        shared.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(
            () => metadata.GetIndexAsync(Substitute.For<D365Tools.Mcp.Tools.IDataverseReader>(), CancellationToken.None));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        var audit = Substitute.For<IAuditSink>();
        var connection = Fixtures.Connection(Fixtures.Service());
        using var metadata = Fixtures.NoMetadata();
        var log = NullLogger.Instance;
        var time = TimeProvider.System;
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(null!, connection, metadata, audit, log, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), null!, metadata, audit, log, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), connection, null!, audit, log, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), connection, metadata, null!, log, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), connection, metadata, audit, null!, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), connection, metadata, audit, log, null!, time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SharedServer(Settings(), connection, metadata, audit, log, "e", null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SharedServer(Settings(), connection, metadata, audit, log, "e", time, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => SharedServer.Create(null!, Profile, connection, audit, log, time));
        Assert.ThrowsExactly<ArgumentNullException>(() => SharedServer.Create(Settings(), null!, connection, audit, log, time));
        using var shared = new SharedServer(Settings(), connection, metadata, audit, log, "e", time, 1);
        Assert.ThrowsExactly<ArgumentNullException>(() => shared.Configure(null!, "a", false));
        Assert.ThrowsExactly<ArgumentException>(() => shared.Configure(new McpServerOptions(), " ", false));
    }

    [TestMethod]
    public void CallerAuditSink_StampsTheCaller()
    {
        var inner = Substitute.For<IAuditSink>();
        var sink = new CallerAuditSink(inner, "caller");
        var entry = new AuditEntry(DateTimeOffset.UnixEpoch, "tool", "profile", "ok", null, null, null, false, 0, 0);

        sink.Write(entry);

        inner.Received(1).Write(entry with { Caller = "caller" });
        Assert.ThrowsExactly<ArgumentNullException>(() => sink.Write(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CallerAuditSink(null!, "caller"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CallerAuditSink(inner, null!));
    }

    [TestMethod]
    public void JsonLineAuditSink_WritesTheCaller()
    {
        var writer = new System.IO.StringWriter();
        new JsonLineAuditSink(writer).Write(new AuditEntry(DateTimeOffset.UnixEpoch, "tool", "profile", "ok", null, null, null, false, 0, 0, Caller: "oid-1"));

        using var document = JsonDocument.Parse(writer.ToString());
        Assert.AreEqual("oid-1", document.RootElement.GetProperty("audit").GetProperty("caller").GetString());
    }
}
