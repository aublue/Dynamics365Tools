// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Http.Configuration;
using D365Tools.Mcp.Http.Hosting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.PowerPlatform.Dataverse.Client;
using ModelContextProtocol.Client;
using NSubstitute;

namespace D365Tools.Mcp.Http.Tests.TestSupport;

/// <summary>
/// The hosted server on an in-memory test server: the Dataverse connection factory is substituted and the bearer
/// handler validates against the local test signing key instead of downloading Entra ID metadata.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
    public const string InitializeBody =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1.0"}}}""";

    private readonly StringWriter _output;
    private readonly TextWriter _writer;

    private TestApp(WebApplication app, StringWriter output, TextWriter writer, IDataverseConnectionFactory connections)
    {
        App = app;
        _output = output;
        _writer = writer;
        Connections = connections;
        Client = app.GetTestServer().CreateClient();
    }

    public WebApplication App { get; }

    public HttpClient Client { get; }

    public IDataverseConnectionFactory Connections { get; }

    /// <summary>Gets the JSON log and audit lines written so far.</summary>
    public string Output
    {
        get
        {
            // The synchronized writer locks on itself.
            lock (_writer)
            {
                return _output.ToString();
            }
        }
    }

    public static Dictionary<string, string?> Variables() => new()
    {
        [HttpSettingsParser.TenantId] = TestTokens.Tenant,
        [HttpSettingsParser.Audience] = TestTokens.Audience,
        [HttpSettingsParser.RequiredRole] = TestTokens.Role,
        [HttpSettingsParser.RequiredScope] = TestTokens.Scope,
        [HttpSettingsParser.DataverseUrl] = "https://example.invalid/",
        [HttpSettingsParser.EnvironmentType] = "Dev",
    };

    public static IEnvironmentVariables Environment(Dictionary<string, string?> variables) =>
        new ProcessEnvironmentVariables(name => variables.GetValueOrDefault(name));

    public static IDataverseConnectionFactory ConnectionFactory(IOrganizationServiceAsync2 service)
    {
        var connections = Substitute.For<IDataverseConnectionFactory>();
        connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new DataverseConnection(
                call.Arg<ConnectionProfile>().Name,
                ConnectionCapabilities.Resolve(call.Arg<ConnectionProfile>(), call.Arg<ConnectionRequest>()),
                service));
        return connections;
    }

    public static void UseTestServer(WebApplicationBuilder builder)
    {
        builder.WebHost.UseTestServer();
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
            configuration.SigningKeys.Add(TestTokens.SigningKey);
            options.Configuration = configuration;
        });
    }

    public static async Task<TestApp> StartAsync(
        Dictionary<string, string?>? variables = null,
        string[]? args = null,
        IOrganizationServiceAsync2? service = null)
    {
        var output = new StringWriter();
        var connections = ConnectionFactory(service ?? Substitute.For<IOrganizationServiceAsync2>());
        var writer = TextWriter.Synchronized(output);
        var host = new HttpHost((_, _) => connections, writer, new StringWriter(), TimeProvider.System);
        var app = await host.BuildAsync(args ?? [], Environment(variables ?? Variables()), UseTestServer, CancellationToken.None)
            ?? throw new InvalidOperationException("startup failed");
        await app.StartAsync();
        return new TestApp(app, output, writer, connections);
    }

    public Task<HttpResponseMessage> PostMcpAsync(string? token, string body = InitializeBody, Action<HttpRequestMessage>? configure = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, HttpHost.McpPath)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        configure?.Invoke(request);
        return Client.SendAsync(request);
    }

    public async Task<McpClient> ConnectAsync(string token)
    {
        var http = App.GetTestServer().CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, HttpHost.McpPath), TransportMode = HttpTransportMode.StreamableHttp },
            http,
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
    }
}
