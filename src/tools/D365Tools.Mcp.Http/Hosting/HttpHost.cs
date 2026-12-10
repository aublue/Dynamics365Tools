// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Http.Configuration;
using D365Tools.Mcp.Http.Security;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Runtime.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace D365Tools.Mcp.Http.Hosting;

/// <summary>
/// Builds and runs the hosted MCP server: reads the settings, opens the one app-only Dataverse connection of the
/// process and serves MCP over Streamable HTTP (stateless) at <see cref="McpPath"/> behind Entra ID authentication,
/// with a data-free health check at <see cref="HealthPath"/>. Logs and audit lines go to standard output as JSON
/// lines; startup errors go to standard error as English messages with their key.
/// </summary>
internal sealed partial class HttpHost
{
    /// <summary>The MCP endpoint.</summary>
    public const string McpPath = "/mcp";

    /// <summary>The health endpoint; anonymous and without data access.</summary>
    public const string HealthPath = "/healthz";

    /// <summary>Exit code of a normal shutdown.</summary>
    public const int ExitOk = 0;

    /// <summary>Exit code when the settings or the connection fail.</summary>
    public const int ExitStartupFailed = 1;

    private const string LogCategory = "D365Tools.Mcp.Http";

    private readonly Func<HttpSettings, ILogger, IDataverseConnectionFactory> _connections;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly TimeProvider _time;

    /// <summary>Creates the host.</summary>
    /// <param name="connections">Creates the connection factory for the settings.</param>
    /// <param name="output">Receives JSON log and audit lines.</param>
    /// <param name="error">Receives startup errors.</param>
    /// <param name="time">The clock.</param>
    public HttpHost(Func<HttpSettings, ILogger, IDataverseConnectionFactory> connections, TextWriter output, TextWriter error, TimeProvider time)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _error = error ?? throw new ArgumentNullException(nameof(error));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>Runs the server with the production services until <paramref name="cancellationToken"/> fires.</summary>
    /// <param name="args">The command-line arguments (MCP settings).</param>
    /// <param name="environment">The environment variables.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>The exit code.</returns>
    public static Task<int> RunAsync(
        IReadOnlyList<string> args,
        IEnvironmentVariables environment,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var host = new HttpHost(
            (_, logger) => HostedServices.Connections(environment, logger), output, error, TimeProvider.System);
        return host.RunAsync(args, environment, null, cancellationToken);
    }

    /// <summary>Builds and runs the server until <paramref name="cancellationToken"/> fires.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="environment">The environment variables.</param>
    /// <param name="configure">Adjusts the builder (tests replace the server and the signing keys).</param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>The exit code.</returns>
    public async Task<int> RunAsync(
        IReadOnlyList<string> args,
        IEnvironmentVariables environment,
        Action<WebApplicationBuilder>? configure,
        CancellationToken cancellationToken)
    {
        var app = await BuildAsync(args, environment, configure, cancellationToken);
        if (app is null)
        {
            return ExitStartupFailed;
        }

        await using (app)
        {
            await app.RunAsync(cancellationToken);
        }

        return ExitOk;
    }

    /// <summary>Builds the application, or writes the startup error and returns null.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="environment">The environment variables.</param>
    /// <param name="configure">Adjusts the builder.</param>
    /// <param name="cancellationToken">Cancels the connection attempt.</param>
    /// <returns>The application, not started.</returns>
    public async Task<WebApplication?> BuildAsync(
        IReadOnlyList<string> args,
        IEnvironmentVariables environment,
        Action<WebApplicationBuilder>? configure,
        CancellationToken cancellationToken)
    {
        var logs = new JsonLineLoggerProvider(_output, _time);
        using var startupLoggers = new LoggerFactory([logs]);
        try
        {
            var hosted = new HostedServices.HostedEnvironment(environment ?? throw new ArgumentNullException(nameof(environment)));
            var mcp = SettingsParser.Parse(args, hosted);
            var http = HttpSettingsParser.Parse(environment, mcp);
            var profile = Profile(mcp, http);
            var connections = _connections(http, startupLoggers.CreateLogger("connection"));
            var connection = await connections.ConnectAsync(profile, new ConnectionRequest(mcp.AllowWrite, mcp.AllowProductionWrite), cancellationToken);
            return Build(mcp, http, profile, connection, logs, configure);
        }
        catch (D365Exception exception)
        {
            await _error.WriteLineAsync(EnglishMessages.Default.Format(exception.Error).AsMemory(), cancellationToken);
            return null;
        }
    }

    private static ConnectionProfile Profile(McpSettings mcp, HttpSettings http) => new()
    {
        Name = mcp.ProfileName,
        EnvironmentUrl = http.DataverseUrl,
        EnvironmentType = http.EnvironmentType,
        Authentication = http.Authentication,
    };

    private WebApplication Build(
        McpSettings mcp,
        HttpSettings http,
        ConnectionProfile profile,
        DataverseConnection connection,
        JsonLineLoggerProvider logs,
        Action<WebApplicationBuilder>? configure)
    {
        var builder = WebApplication.CreateSlimBuilder();
        ConfigureLogging(builder.Logging, logs);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ListenAnyIP(http.Port);
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = http.MaxRequestBodyBytes;
        });
        builder.Services.AddSingleton(services => SharedServer.Create(
            mcp, profile, connection, new JsonLineAuditSink(_output), services.GetRequiredService<ILoggerFactory>().CreateLogger(DataverseMcpServer.Name), _time));
        AuthenticationSetup.Add(builder.Services, http);
        RequestGuards.AddRateLimiting(builder.Services, http);
        builder.Services.AddMcpServer().WithHttpTransport(options =>
        {
            options.Stateless = true;
            options.ConfigureSessionOptions = (context, server, _) => ConfigureSession(context, server, http);
        });
        configure?.Invoke(builder);
        var app = builder.Build();
        MapEndpoints(app, http);
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        LogReady(logger, http.DataverseUrl.Host, http.EnvironmentType, mcp.Toolsets, mcp.AllowWrite);
        return app;
    }

    private static void ConfigureLogging(ILoggingBuilder logging, JsonLineLoggerProvider logs)
    {
        // Stryker disable once Statement: equivalent today, the slim builder registers no provider; guards against a default console logger.
        logging.ClearProviders();
        logging.AddProvider(logs);
        logging.AddFilter("Microsoft", LogLevel.Warning);
        logging.AddFilter("ModelContextProtocol", LogLevel.Warning);
    }

    private static Task ConfigureSession(HttpContext context, ModelContextProtocol.Server.McpServerOptions server, HttpSettings http)
    {
        // The authorization policy guarantees the object id before the transport runs.
        var caller = CallerClaims.ObjectIdOf(context.User)!;
        context.RequestServices.GetRequiredService<SharedServer>().Configure(server, caller, CallerClaims.HasRole(context.User, http.WriteRole));
        return Task.CompletedTask;
    }

    private static void MapEndpoints(WebApplication app, HttpSettings http)
    {
        // Created now, so the connection is disposed with the application even when no request arrived.
        app.Services.GetRequiredService<SharedServer>();
        // WebApplication adds authentication and authorization in front of these middlewares.
        app.Use((context, next) => RequestGuards.Check(context, next, http.MaxRequestBodyBytes));
        app.UseRateLimiter();
        app.MapGet(HealthPath, () => Results.Text("ok")).AllowAnonymous().DisableRateLimiting();
        app.MapMcp(McpPath).RequireAuthorization(AuthenticationSetup.Policy).RequireRateLimiting(RequestGuards.RateLimitPolicy);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hosted MCP server ready for {Environment} ({EnvironmentType}), toolsets {Toolsets}, writes allowed: {Writes}")]
    private static partial void LogReady(ILogger logger, string environment, EnvironmentType environmentType, IEnumerable<Toolset> toolsets, bool writes);
}
