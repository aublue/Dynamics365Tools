// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Reflection;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Mcp.Tests.Hosting;

/// <summary>Runs the real server through <see cref="McpHost"/> and talks to it with the SDK client over in-memory pipes.</summary>
[TestClass]
public sealed class McpHostTests
{
    private static readonly ConnectionProfile Profile = new()
    {
        Name = "dev",
        EnvironmentUrl = new Uri("https://example.invalid/"),
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode, ClientId = "client" },
    };

    private static IEnvironmentVariables NoVariables => new ProcessEnvironmentVariables(_ => null);

    private static (McpHost Host, IDataverseConnectionFactory Connections, StringWriter Error) CreateHost(IOrganizationServiceAsync2 service)
    {
        var profiles = Substitute.For<IConnectionProfileStore>();
        profiles.GetAsync("dev", Arg.Any<CancellationToken>()).Returns(Profile);
        profiles.GetAsync(Arg.Is<string>(name => name != "dev"), Arg.Any<CancellationToken>())
            .ThrowsAsync(new D365Exception(ConnectionErrorKeys.ProfileNotFound, new TranslationArgument("name", "other")));
        var connections = Substitute.For<IDataverseConnectionFactory>();
        connections.ConnectAsync(Profile, Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Fixtures.Connection(service, canWrite: call.Arg<ConnectionRequest>().Write));
        var error = new StringWriter();
        var host = new McpHost(profiles, connections, new TextWriterLoggerFactory(error, LogLevel.Warning), new JsonLineAuditSink(error), error);
        return (host, connections, error);
    }

    [TestMethod]
    public async Task Client_ListsAndCallsTools_OverTheProtocol()
    {
        var service = Fixtures.Service();
        Fixtures.ReturnPages(service, Fixtures.Page([Fixtures.Account(1)]));
        var response = new WhoAmIResponse();
        response.Results["UserId"] = Guid.Parse("00000000-0000-0000-0000-000000000001");
        response.Results["BusinessUnitId"] = Guid.Parse("00000000-0000-0000-0000-000000000002");
        response.Results["OrganizationId"] = Guid.Parse("00000000-0000-0000-0000-000000000003");
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(response);
        var (host, connections, error) = CreateHost(service);
        var toServer = new Pipe();
        var toClient = new Pipe();

        var run = host.RunAsync(["--profile", "dev", "--metadata-snapshot", Fixtures.SnapshotFolder], NoVariables, toServer.Reader.AsStream(), toClient.Writer.AsStream(), CancellationToken.None);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())))
        {
            Assert.AreEqual(DataverseMcpServer.Name, client.ServerInfo!.Name);
            Assert.AreEqual(DataverseMcpServer.Instructions, client.ServerInstructions);
            Assert.AreEqual(
                typeof(DataverseMcpServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
                client.ServerInfo.Version);
            var tools = await client.ListToolsAsync();
            CollectionAssert.AreEqual(new[] { "retrieve", "retrieve_multiple", "whoami" }, tools.Select(tool => tool.Name).ToArray());

            var query = await client.CallToolAsync("retrieve_multiple", new Dictionary<string, object?> { ["table"] = "account", ["columns"] = new[] { "name" } });
            var denied = await client.CallToolAsync("retrieve_multiple", new Dictionary<string, object?> { ["table"] = "email", ["columns"] = new[] { "subject" } });
            var whoAmI = await client.CallToolAsync("whoami");

            Assert.IsNull(query.IsError);
            StringAssert.Contains(((TextContentBlock)query.Content.Single()).Text, "\"name\":\"Account 001\"");
            Assert.IsTrue(denied.IsError);
            StringAssert.Contains(((TextContentBlock)denied.Content.Single()).Text, "mcp.access.tableDenied");
            StringAssert.Contains(((TextContentBlock)whoAmI.Content.Single()).Text, "\"canWrite\":false");
        }

        await toServer.Writer.CompleteAsync();
        Assert.AreEqual(McpHost.ExitOk, await run.WaitAsync(TimeSpan.FromSeconds(30)));
        await connections.Received(1).ConnectAsync(Profile, new ConnectionRequest(false, false), Arg.Any<CancellationToken>());
        var auditLines = error.ToString().Split(Environment.NewLine).Where(line => line.StartsWith("{\"audit\"", StringComparison.Ordinal)).ToList();
        Assert.AreEqual(3, auditLines.Count);
        Assert.IsFalse(error.ToString().Contains("Account 001", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Run_WriteFlags_AreRequestedFromTheConnection()
    {
        var (host, connections, _) = CreateHost(Fixtures.Service());

        var exit = await host.RunAsync(["--profile", "dev", "--allow-write", "--allow-production-write"], NoVariables, new MemoryStream(), new MemoryStream(), CancellationToken.None);

        Assert.AreEqual(McpHost.ExitOk, exit);
        await connections.Received(1).ConnectAsync(Profile, new ConnectionRequest(true, true), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Run_InvalidSettings_WritesErrorAndFails()
    {
        var (host, connections, error) = CreateHost(Fixtures.Service());

        var exit = await host.RunAsync(["--bogus"], NoVariables, new MemoryStream(), new MemoryStream(), CancellationToken.None);

        Assert.AreEqual(McpHost.ExitStartupFailed, exit);
        Assert.AreEqual("The option --bogus is unknown. (mcp.settings.unknownOption)" + Environment.NewLine, error.ToString());
        Assert.AreEqual(0, connections.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Run_UnknownProfile_WritesErrorAndFails()
    {
        var (host, _, error) = CreateHost(Fixtures.Service());
        var output = new MemoryStream();

        var exit = await host.RunAsync(["--profile", "other"], NoVariables, new MemoryStream(), output, CancellationToken.None);

        Assert.AreEqual(McpHost.ExitStartupFailed, exit);
        StringAssert.Contains(error.ToString(), "(connection.profile.notFound)");
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public async Task RunStdio_DefaultServices_FailWithoutProfileFile()
    {
        var directory = Directory.CreateTempSubdirectory("d365tools-mcp-tests-");
        try
        {
            var variables = new Dictionary<string, string>
            {
                ["XDG_CONFIG_HOME"] = directory.FullName,
                ["XDG_CACHE_HOME"] = directory.FullName,
                ["DVT_MCP_PROFILE"] = "dev",
            };
            using var error = new StringWriter();

            var exit = await McpHost.RunStdioAsync([], new ProcessEnvironmentVariables(name => variables.GetValueOrDefault(name)), error, new MemoryStream(), new MemoryStream(), CancellationToken.None);

            Assert.AreEqual(McpHost.ExitStartupFailed, exit);
            StringAssert.Contains(error.ToString(), "(connection.profile.notFound)");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_And_Composition_ValidateArguments()
    {
        var profiles = Substitute.For<IConnectionProfileStore>();
        var connections = Substitute.For<IDataverseConnectionFactory>();
        using var loggers = new TextWriterLoggerFactory(TextWriter.Null, LogLevel.Warning);
        var audit = new RecordingAuditSink();

        Assert.ThrowsExactly<ArgumentNullException>(() => new McpHost(null!, connections, loggers, audit, TextWriter.Null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McpHost(profiles, null!, loggers, audit, TextWriter.Null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McpHost(profiles, connections, null!, audit, TextWriter.Null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McpHost(profiles, connections, loggers, null!, TextWriter.Null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McpHost(profiles, connections, loggers, audit, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => DefaultServices.CreateHost(null!, TextWriter.Null, loggers));
        Assert.ThrowsExactly<ArgumentNullException>(() => DefaultServices.CreateHost(NoVariables, null!, loggers));
        Assert.ThrowsExactly<ArgumentNullException>(() => DefaultServices.CreateHost(NoVariables, TextWriter.Null, null!));
    }

    [TestMethod]
    public void HostProgram_IsTheStdioEntryPoint()
    {
        var main = typeof(D365Tools.Mcp.Host.Program).GetMethod("Main")!;

        Assert.AreEqual(typeof(Task<int>), main.ReturnType);
        Assert.AreEqual("d365tools-mcp", typeof(D365Tools.Mcp.Host.Program).Assembly.GetName().Name);
    }
    private const string RecordId = "00000000-0000-0000-0000-0000000000a1";

    private static IOrganizationServiceAsync2 WritableService()
    {
        var service = Fixtures.Service();
        service.RetrieveAsync("account", Guid.Parse(RecordId), Arg.Any<Microsoft.Xrm.Sdk.Query.ColumnSet>(), Arg.Any<CancellationToken>())
            .Returns(new Entity("account", Guid.Parse(RecordId)) { ["name"] = "Contoso" });
        return service;
    }

    private static async Task<(int Exit, string Error)> WithClient(
        IOrganizationServiceAsync2 service,
        McpClientOptions? options,
        Func<McpClient, Task> use)
    {
        var (host, _, error) = CreateHost(service);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var run = host.RunAsync(
            ["--profile", "dev", "--allow-write", "--metadata-snapshot", Fixtures.SnapshotFolder],
            NoVariables,
            toServer.Reader.AsStream(),
            toClient.Writer.AsStream(),
            CancellationToken.None);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), options))
        {
            await use(client);
        }

        await toServer.Writer.CompleteAsync();
        return (await run.WaitAsync(TimeSpan.FromSeconds(30)), error.ToString());
    }

    [TestMethod]
    public async Task Client_WithElicitation_ApprovesTheWriteInTheDialog()
    {
        var service = WritableService();
        var messages = new List<string>();
        var options = new McpClientOptions
        {
            Handlers = new McpClientHandlers
            {
                ElicitationHandler = (request, _) =>
                {
                    messages.Add(request!.Message);
                    return ValueTask.FromResult(new ElicitResult
                    {
                        Action = "accept",
                        Content = new Dictionary<string, System.Text.Json.JsonElement> { ["confirm"] = System.Text.Json.JsonElement.Parse("true") },
                    });
                },
            },
        };

        var (exit, error) = await WithClient(service, options, async client =>
        {
            var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();
            CollectionAssert.Contains(tools, "delete");
            var result = await client.CallToolAsync("delete", new Dictionary<string, object?> { ["table"] = "account", ["id"] = RecordId });
            StringAssert.Contains(((TextContentBlock)result.Content.Single()).Text, "\"status\":\"executed\"");
        });

        Assert.AreEqual(McpHost.ExitOk, exit);
        StringAssert.StartsWith(messages.Single(), "Confirm delete on table account in example.invalid (profile dev).");
        await service.Received(1).DeleteAsync("account", Guid.Parse(RecordId), Arg.Any<CancellationToken>());
        StringAssert.Contains(error, "\"stage\":\"execute\",\"confirmation\":\"elicitation\"");
        Assert.IsFalse(error.Contains("Contoso", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Client_WithoutElicitation_ConfirmsWithTheToken()
    {
        var service = WritableService();
        string? token = null;

        var (exit, error) = await WithClient(service, null, async client =>
        {
            var arguments = new Dictionary<string, object?> { ["table"] = "account", ["id"] = RecordId, ["values"] = new Dictionary<string, object?> { ["name"] = "Fabrikam" } };
            var preview = System.Text.Json.Nodes.JsonNode.Parse(((TextContentBlock)(await client.CallToolAsync("update", arguments)).Content.Single()).Text)!;
            Assert.AreEqual("confirmationRequired", preview["status"]!.GetValue<string>());
            token = preview["confirmationToken"]!.GetValue<string>();
            await service.DidNotReceive().UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>());

            arguments["confirmationToken"] = token;
            var executed = await client.CallToolAsync("update", arguments);
            StringAssert.Contains(((TextContentBlock)executed.Content.Single()).Text, "\"status\":\"executed\"");
        });

        Assert.AreEqual(McpHost.ExitOk, exit);
        await service.Received(1).UpdateAsync(Arg.Is<Entity>(entity => (string)entity["name"] == "Fabrikam"), Arg.Any<CancellationToken>());
        Assert.IsFalse(error.Contains(token!, StringComparison.Ordinal));
        Assert.IsFalse(error.Contains("Fabrikam", StringComparison.Ordinal));
        StringAssert.Contains(error, "\"columns\":[\"name\"],\"stage\":\"preview\"");
    }
}
