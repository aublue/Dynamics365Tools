// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Hosting;

/// <summary>The schema resources through the real server and the SDK client over in-memory pipes.</summary>
[TestClass]
public sealed class SchemaResourceTests
{
    private static readonly ConnectionProfile Profile = new()
    {
        Name = "dev",
        EnvironmentUrl = new Uri("https://example.invalid/"),
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode, ClientId = "client" },
    };

    private static async Task WithClient(string[] args, Func<McpClient, Task> test)
    {
        var profiles = Substitute.For<IConnectionProfileStore>();
        profiles.GetAsync("dev", Arg.Any<CancellationToken>()).Returns(Profile);
        var connections = Substitute.For<IDataverseConnectionFactory>();
        var service = Fixtures.Service();
        connections.ConnectAsync(Profile, Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Fixtures.Connection(service));
        var error = new StringWriter();
        var host = new McpHost(profiles, connections, new TextWriterLoggerFactory(error, LogLevel.Warning), new RecordingAuditSink(), error);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var run = host.RunAsync(["--profile", "dev", .. args], new ProcessEnvironmentVariables(_ => null), toServer.Reader.AsStream(), toClient.Writer.AsStream(), CancellationToken.None);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())))
        {
            await test(client);
        }

        await toServer.Writer.CompleteAsync();
        Assert.AreEqual(McpHost.ExitOk, await run.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.AreEqual(0, service.ReceivedCalls().Count());
    }

    private static string Text(ReadResourceResult result) => ((TextResourceContents)result.Contents.Single()).Text;

    [TestMethod]
    public async Task Resources_AreListedAndReadable()
    {
        await WithClient(["--toolsets", "data,metadata", "--metadata-snapshot", Fixtures.SnapshotFolder, "--deny-tables", "contact"], async client =>
        {
            Assert.IsNotNull(client.ServerCapabilities.Resources);
            var resources = await client.ListResourcesAsync();
            var templates = await client.ListResourceTemplatesAsync();
            var index = await client.ReadResourceAsync(SchemaResources.IndexUri);
            var account = await client.ReadResourceAsync("dataverse://schema/account");
            var tools = await client.ListToolsAsync();

            CollectionAssert.AreEqual(
                new[] { "dataverse://schema", "dataverse://schema/account", "dataverse://schema/acme_project" },
                resources.Select(resource => resource.Uri).ToArray());
            Assert.AreEqual(("account", "Account", "application/json"), (resources[1].Name, resources[1].Title, resources[1].MimeType));
            Assert.AreEqual(SchemaResources.TableTemplate, templates.Single().UriTemplate);
            Assert.AreEqual(
                ("table-schema", "Dataverse table schema", "Compact schema of one table: primary columns, entity set, columns with types, keys.", "application/json"),
                (templates[0].Name, templates[0].Title, templates[0].Description, templates[0].MimeType));
            Assert.AreEqual(
                ("schema-index", "Dataverse tables", "Logical names of the tables this server may access.", "application/json"),
                (resources[0].Name, resources[0].Title, resources[0].Description, resources[0].MimeType));
            Assert.AreEqual("""{"tables":["account","acme_project"]}""", Text(index));
            Assert.AreEqual("application/json", index.Contents.Single().MimeType);
            var description = JsonNode.Parse(Text(account))!;
            Assert.AreEqual("accounts", description["entitySet"]!.GetValue<string>());
            Assert.AreEqual(18, description["columns"]!.AsArray().Count);
            Assert.IsFalse(Text(account).Contains("\"options\"", StringComparison.Ordinal));
            Assert.AreEqual(6, tools.Count);
        });
    }

    [TestMethod]
    [DataRow("dataverse://schema/contact")]
    [DataRow("dataverse://schema/lead")]
    [DataRow("dataverse://other")]
    public async Task Read_BlockedOrUnknownTable_IsResourceNotFound(string uri)
    {
        await WithClient(["--toolsets", "metadata", "--metadata-snapshot", Fixtures.SnapshotFolder, "--deny-tables", "contact"], async client =>
        {
            var error = await Assert.ThrowsExactlyAsync<McpProtocolException>(() => client.ReadResourceAsync(uri).AsTask());

            Assert.AreEqual(McpErrorCode.ResourceNotFound, error.ErrorCode);
            StringAssert.Contains(error.Message, "(mcp.resource.unknown)");
        });
    }

    [TestMethod]
    public async Task Read_BrokenSnapshot_IsAnErrorWithTheKey()
    {
        var folder = Directory.CreateTempSubdirectory("d365tools-mcp-resources-");
        try
        {
            await WithClient(["--toolsets", "metadata", "--metadata-snapshot", folder.FullName], async client =>
            {
                var list = await Assert.ThrowsExactlyAsync<McpProtocolException>(() => client.ListResourcesAsync().AsTask());
                var read = await Assert.ThrowsExactlyAsync<McpProtocolException>(() => client.ReadResourceAsync("dataverse://schema/account").AsTask());

                StringAssert.Contains(list.Message, "(mcp.metadata.snapshotInvalid)");
                StringAssert.Contains(read.Message, "(mcp.metadata.snapshotInvalid)");
            });
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task Resources_NeedTheMetadataToolset()
    {
        await WithClient(["--metadata-snapshot", Fixtures.SnapshotFolder], client =>
        {
            Assert.IsNull(client.ServerCapabilities.Resources);
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task Index_OverBudget_IsCut()
    {
        var source = Substitute.For<IMetadataSource>();
        var tables = Enumerable.Range(1, 200).Select(index => new TableInfo { Name = "acme_table" + index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) });
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(new IndexLoad(new MetadataIndex(tables, null), null));
        using var metadata = new MetadataCache(source, TimeSpan.FromMinutes(1), TimeProvider.System);
        var resources = new SchemaResources(Fixtures.Connection(Fixtures.Service()), Fixtures.Settings(budget: 1_000), metadata);

        var text = Text(await resources.ReadAsync(SchemaResources.IndexUri, CancellationToken.None));

        Assert.IsTrue(text.Length <= 1_000);
        Assert.IsTrue(JsonNode.Parse(text)!["truncated"]!.GetValue<bool>());
        Assert.AreEqual(201, (await resources.ListAsync(CancellationToken.None)).Resources.Count);
    }

    [TestMethod]
    public async Task Constructor_RejectsNulls()
    {
        using var metadata = Fixtures.NoMetadata();
        var connection = Fixtures.Connection(Fixtures.Service());

        Assert.ThrowsExactly<ArgumentNullException>(() => new SchemaResources(null!, Fixtures.Settings(), metadata));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SchemaResources(connection, null!, metadata));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SchemaResources(connection, Fixtures.Settings(), null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new SchemaResources(connection, Fixtures.Settings(), metadata).ReadAsync(null!, CancellationToken.None).AsTask());
    }
}
