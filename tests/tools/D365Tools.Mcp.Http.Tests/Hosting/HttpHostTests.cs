// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Http.Configuration;
using D365Tools.Mcp.Http.Hosting;
using D365Tools.Mcp.Http.Tests.TestSupport;
using D365Tools.Mcp.Server;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using ModelContextProtocol.Client;
using NSubstitute;

namespace D365Tools.Mcp.Http.Tests.Hosting;

/// <summary>The hosted server end to end over an in-memory test server with locally signed tokens.</summary>
[TestClass]
public sealed class HttpHostTests
{
    [TestMethod]
    public async Task Health_IsAnonymous_AndTouchesNoData()
    {
        var service = Substitute.For<IOrganizationServiceAsync2>();
        await using var app = await TestApp.StartAsync(service: service);

        using var response = await app.Client.GetAsync(HttpHost.HealthPath);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("ok", await response.Content.ReadAsStringAsync());
        Assert.IsEmpty(service.ReceivedCalls());
    }

    [TestMethod]
    public async Task Mcp_WithoutToken_IsChallengedWithResourceMetadata()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.PostMcpAsync(null);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = response.Headers.WwwAuthenticate.Single();
        Assert.AreEqual("Bearer", challenge.Scheme);
        StringAssert.Contains(challenge.Parameter, "resource_metadata=");
    }

    [TestMethod]
    public async Task ResourceMetadata_NamesTheTenantAuthorityAndScope()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.Client.GetAsync("/.well-known/oauth-protected-resource/mcp");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.AreEqual(TestTokens.Issuer, root.GetProperty("authorization_servers")[0].GetString());
        Assert.AreEqual(TestTokens.Audience + "/" + TestTokens.Scope, root.GetProperty("scopes_supported")[0].GetString());
        Assert.AreEqual("header", root.GetProperty("bearer_methods_supported")[0].GetString());
        Assert.AreEqual(DataverseMcpServer.Name, root.GetProperty("resource_name").GetString());
        StringAssert.EndsWith(root.GetProperty("resource").GetString(), "/mcp");
    }

    [TestMethod]
    public async Task ResourceMetadata_UsesTheConfiguredResource_AndNoScopeWithoutRequiredScope()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.Resource] = "https://mcp.example.invalid/mcp";
        variables.Remove(HttpSettingsParser.RequiredScope);
        await using var app = await TestApp.StartAsync(variables);

        using var response = await app.Client.GetAsync("/.well-known/oauth-protected-resource/mcp");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("https://mcp.example.invalid/mcp", document.RootElement.GetProperty("resource").GetString());
        Assert.IsFalse(document.RootElement.TryGetProperty("scopes_supported", out var scopes) && scopes.GetArrayLength() > 0);
    }

    [TestMethod]
    [DataRow("issuer")]
    [DataRow("audience")]
    [DataRow("expired")]
    [DataRow("key")]
    [DataRow("unsigned")]
    [DataRow("garbage")]
    public async Task Mcp_WithInvalidToken_IsUnauthorized(string defect)
    {
        await using var app = await TestApp.StartAsync();
        var claims = TestTokens.Claims(roles: [TestTokens.Role]);
        var token = defect switch
        {
            "issuer" => TestTokens.Create(claims, d => d.Issuer = "https://login.microsoftonline.com/44444444-4444-4444-4444-444444444444/v2.0"),
            "audience" => TestTokens.Create(claims, d => d.Audience = "api://other"),
            // Beyond the two-minute clock skew, but inside the five-minute default.
            "expired" => TestTokens.Create(claims, d => (d.NotBefore, d.Expires) = (DateTime.UtcNow.AddMinutes(-30), DateTime.UtcNow.AddMinutes(-3))),
            "key" => TestTokens.Create(claims, otherKey: true),
            "unsigned" => TestTokens.Create(claims, d => d.SigningCredentials = null),
            _ => "not-a-token",
        };

        using var response = await app.PostMcpAsync(token);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task Mcp_WithoutRoleOrScope_IsForbidden()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.PostMcpAsync(TestTokens.App(roles: ["Other.Role"]));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task Mcp_WithoutObjectId_IsForbidden()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.PostMcpAsync(TestTokens.Create(TestTokens.Claims(caller: null, roles: [TestTokens.Role])));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task UnknownPath_NeedsAuthentication()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.Client.GetAsync("/other");

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task Mcp_WithDelegatedScope_IsAccepted()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.PostMcpAsync(TestTokens.Create(TestTokens.Claims(scope: "openid " + TestTokens.Scope)));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task Client_ListsAndCallsTools_AndTheAuditNamesTheCaller()
    {
        var service = Substitute.For<IOrganizationServiceAsync2>();
        var whoAmI = new WhoAmIResponse();
        whoAmI.Results["UserId"] = Guid.Parse("00000000-0000-0000-0000-000000000001");
        whoAmI.Results["BusinessUnitId"] = Guid.Parse("00000000-0000-0000-0000-000000000002");
        whoAmI.Results["OrganizationId"] = Guid.Parse("00000000-0000-0000-0000-000000000003");
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(whoAmI);
        await using var app = await TestApp.StartAsync(service: service);
        var token = TestTokens.App();

        await using (var client = await app.ConnectAsync(token))
        {
            Assert.AreEqual(DataverseMcpServer.Name, client.ServerInfo!.Name);
            var tools = await client.ListToolsAsync();
            Assert.Contains("whoami", tools.Select(tool => tool.Name));
            Assert.DoesNotContain("create", tools.Select(tool => tool.Name));
            var result = await client.CallToolAsync("whoami");
            Assert.IsFalse(result.IsError ?? false);
        }

        var audit = app.Output.Split('\n').Single(line => line.Contains("\"audit\"", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(audit);
        var entry = document.RootElement.GetProperty("audit");
        Assert.AreEqual("whoami", entry.GetProperty("tool").GetString());
        Assert.AreEqual(TestTokens.Caller, entry.GetProperty("caller").GetString());
        Assert.AreEqual("hosted", entry.GetProperty("profile").GetString());
        Assert.DoesNotContain(token, app.Output);
        Assert.DoesNotContain("eyJ", app.Output);
    }

    [TestMethod]
    public async Task Connection_IsAppOnlyAndReadOnly_ByDefault()
    {
        await using var app = await TestApp.StartAsync();

        await app.Connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(profile =>
                profile.Name == "hosted"
                && profile.EnvironmentUrl == new Uri("https://example.invalid/")
                && profile.EnvironmentType == EnvironmentType.Dev
                && profile.Authentication.Kind == AuthenticationKind.ManagedIdentity
                && profile.Authentication.TenantId == TestTokens.Tenant),
            new ConnectionRequest(false, false),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task WriteTools_AreOffered_OnlyToCallersWithTheWriteRole()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.WriteRole] = TestTokens.WriteRole;
        await using var app = await TestApp.StartAsync(variables, ["--allow-write"]);

        await using var writer = await app.ConnectAsync(TestTokens.App(roles: [TestTokens.Role, TestTokens.WriteRole]));
        await using var reader = await app.ConnectAsync(TestTokens.App(TestTokens.OtherCaller));

        Assert.Contains("create", (await writer.ListToolsAsync()).Select(tool => tool.Name));
        Assert.DoesNotContain("create", (await reader.ListToolsAsync()).Select(tool => tool.Name));
        await app.Connections.Received(1).ConnectAsync(Arg.Any<ConnectionProfile>(), new ConnectionRequest(true, false), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task RateLimit_IsPerCaller_AndAnswersWithRetryAfter()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.RateLimit] = "2";
        await using var app = await TestApp.StartAsync(variables);
        var token = TestTokens.App();

        using var first = await app.PostMcpAsync(token);
        using var second = await app.PostMcpAsync(token);
        using var third = await app.PostMcpAsync(token);
        using var other = await app.PostMcpAsync(TestTokens.App(TestTokens.OtherCaller));
        using var health = await app.Client.GetAsync(HttpHost.HealthPath);

        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.AreEqual(TimeSpan.FromSeconds(60), third.Headers.RetryAfter!.Delta);
        Assert.AreEqual(HttpStatusCode.OK, other.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, health.StatusCode);
    }

    [TestMethod]
    public async Task BrowserRequests_AreRefused_WithoutCorsHeaders()
    {
        await using var app = await TestApp.StartAsync();

        using var response = await app.PostMcpAsync(TestTokens.App(), configure: request => request.Headers.Add("Origin", "https://evil.example.invalid"));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [TestMethod]
    public async Task OversizedBodies_AreRefused()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.MaxRequestBytes] = "1024";
        await using var app = await TestApp.StartAsync(variables);

        using var atLimit = await app.PostMcpAsync(TestTokens.App(), TestApp.InitializeBody.PadRight(1024));
        using var aboveLimit = await app.PostMcpAsync(TestTokens.App(), TestApp.InitializeBody.PadRight(1025));

        Assert.AreEqual(HttpStatusCode.OK, atLimit.StatusCode);
        Assert.AreEqual(HttpStatusCode.RequestEntityTooLarge, aboveLimit.StatusCode);
    }

    [TestMethod]
    public async Task Logs_AreJsonLines_WithTheReadyLine_AndWithoutFrameworkInformation()
    {
        await using var app = await TestApp.StartAsync();
        using var response = await app.PostMcpAsync(TestTokens.App());
        using var unauthorized = await app.PostMcpAsync(null);

        var logs = app.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonElement.Parse(line))
            .Where(line => line.TryGetProperty("category", out _))
            .Select(line => (Category: line.GetProperty("category").GetString()!, Level: line.GetProperty("level").GetString()!, Message: line.GetProperty("message").GetString()!))
            .ToList();

        var ready = logs.Single(log => log.Category == "D365Tools.Mcp.Http");
        Assert.AreEqual("Information", ready.Level);
        Assert.AreEqual("Hosted MCP server ready for example.invalid (Dev), toolsets Data, writes allowed: False", ready.Message);
        Assert.IsFalse(logs.Any(log => log.Level == "Information" && log.Category.StartsWith("Microsoft", StringComparison.Ordinal)));
        Assert.IsFalse(logs.Any(log => log.Level == "Information" && log.Category.StartsWith("ModelContextProtocol", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Build_WritesStartupErrors_AndReturnsNull()
    {
        var error = new System.IO.StringWriter();
        var host = new HttpHost((_, _) => TestApp.ConnectionFactory(Substitute.For<IOrganizationServiceAsync2>()), System.IO.TextWriter.Null, error, TimeProvider.System);
        var variables = TestApp.Variables();
        variables.Remove(HttpSettingsParser.TenantId);

        var exit = await host.RunAsync([], TestApp.Environment(variables), TestApp.UseTestServer, CancellationToken.None);

        Assert.AreEqual(HttpHost.ExitStartupFailed, exit);
        StringAssert.Contains(error.ToString(), "(mcp.http.settingMissing)");
        StringAssert.Contains(error.ToString(), HttpSettingsParser.TenantId);
    }

    [TestMethod]
    public async Task Build_ReportsConnectionFailures()
    {
        var connections = Substitute.For<IDataverseConnectionFactory>();
        connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns<DataverseConnection>(_ => throw new D365Tools.Runtime.Errors.D365Exception(
                D365Tools.Connection.ConnectionErrorKeys.DataverseConnectFailed, new D365Tools.Runtime.I18n.TranslationArgument("host", "example.invalid")));
        var error = new System.IO.StringWriter();
        var host = new HttpHost((_, _) => connections, System.IO.TextWriter.Null, error, TimeProvider.System);

        var app = await host.BuildAsync([], TestApp.Environment(TestApp.Variables()), TestApp.UseTestServer, CancellationToken.None);

        Assert.IsNull(app);
        StringAssert.Contains(error.ToString(), "example.invalid");
    }

    [TestMethod]
    public async Task Run_WithProductionServices_FailsBeforeAnyNetworkCall_ForAKeyringSecret()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.Authentication] = "ClientSecret";
        variables[HttpSettingsParser.ClientId] = "client";
        variables[HttpSettingsParser.SecretReference] = "keyring:dataverse";
        var error = new System.IO.StringWriter();

        var exit = await HttpHost.RunAsync([], TestApp.Environment(variables), System.IO.TextWriter.Null, error, CancellationToken.None);

        Assert.AreEqual(HttpHost.ExitStartupFailed, exit);
        StringAssert.Contains(error.ToString(), "keyring:dataverse");
    }

    [TestMethod]
    public async Task Host_RejectsNullArguments()
    {
        Func<HttpSettings, Microsoft.Extensions.Logging.ILogger, IDataverseConnectionFactory> connections = (_, _) => Substitute.For<IDataverseConnectionFactory>();
        var writer = System.IO.TextWriter.Null;
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpHost(null!, writer, writer, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpHost(connections, null!, writer, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpHost(connections, writer, null!, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpHost(connections, writer, writer, null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => new HttpHost(connections, writer, writer, TimeProvider.System).BuildAsync([], null!, null, CancellationToken.None));
    }

    [TestMethod]
    public async Task Run_ServesOnKestrelUntilCancelled_AndDisposesTheConnection()
    {
        var service = Substitute.For<IOrganizationServiceAsync2, IDisposable>();
        var host = new HttpHost((_, _) => TestApp.ConnectionFactory(service), System.IO.TextWriter.Null, System.IO.TextWriter.Null, TimeProvider.System);
        var variables = TestApp.Variables();
        var port = FreePort();
        variables[HttpSettingsParser.Port] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var run = host.RunAsync([], TestApp.Environment(variables), null, stop.Token);
        using var response = await GetHealthAsync(port);
        await stop.CancelAsync();

        Assert.AreEqual(HttpHost.ExitOk, await run);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsFalse(response.Headers.Contains("Server"));
        ((IDisposable)service).Received(1).Dispose();
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task<System.Net.Http.HttpResponseMessage> GetHealthAsync(int port)
    {
        using var client = new System.Net.Http.HttpClient();
        var url = new Uri($"http://127.0.0.1:{port}{HttpHost.HealthPath}");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await client.GetAsync(url);
            }
            catch (System.Net.Http.HttpRequestException) when (attempt < 100)
            {
                await Task.Delay(100);
            }
        }
    }
}
