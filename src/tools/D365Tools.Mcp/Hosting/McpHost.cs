// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Hosting;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Server;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace D365Tools.Mcp.Hosting;

/// <summary>
/// Runs the server over a pair of streams: reads the settings, opens the connection of the profile (read-only
/// unless write access is allowed) and serves until the input ends. Startup errors are written as English messages
/// with their key to the error writer, never to the protocol stream.
/// </summary>
public sealed class McpHost
{
    /// <summary>Exit code of a normal end (the client closed the input).</summary>
    public const int ExitOk = 0;

    /// <summary>Exit code when the settings, the profile or the connection fail.</summary>
    public const int ExitStartupFailed = 1;

    private readonly IConnectionProfileStore _profiles;
    private readonly IDataverseConnectionFactory _connections;
    private readonly ILoggerFactory _loggers;
    private readonly IAuditSink _audit;
    private readonly TextWriter _error;
    private readonly string? _cacheDirectory;
    private readonly Func<ConnectionProfile, McpSettings, IScreenshotBrowser>? _browsers;

    /// <summary>Creates the host.</summary>
    /// <param name="profiles">The profile store.</param>
    /// <param name="connections">Opens Dataverse sessions.</param>
    /// <param name="loggers">Creates loggers (writing to standard error).</param>
    /// <param name="audit">Receives the audit entries.</param>
    /// <param name="error">Receives startup errors.</param>
    /// <param name="cacheDirectory">The cache directory for the optional metadata disk cache; null disables it.</param>
    /// <param name="browsers">Creates the screenshot browser of a profile; null leaves the screenshot tool out.</param>
    public McpHost(
        IConnectionProfileStore profiles,
        IDataverseConnectionFactory connections,
        ILoggerFactory loggers,
        IAuditSink audit,
        TextWriter error,
        string? cacheDirectory = null,
        Func<ConnectionProfile, McpSettings, IScreenshotBrowser>? browsers = null)
    {
        _cacheDirectory = cacheDirectory;
        _browsers = browsers;
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _loggers = loggers ?? throw new ArgumentNullException(nameof(loggers));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _error = error ?? throw new ArgumentNullException(nameof(error));
    }

    /// <summary>
    /// Runs the server with the default services over the given streams, or the command <c>browser install</c>, which
    /// installs the Firefox build of the screenshot tool and ends.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="environment">The environment variables.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="input">Standard input (protocol messages from the client).</param>
    /// <param name="output">Standard output (protocol messages to the client).</param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunStdioAsync(
        IReadOnlyList<string> args,
        IEnvironmentVariables environment,
        TextWriter error,
        Stream input,
        Stream output,
        CancellationToken cancellationToken)
    {
        if (BrowserCommand.Matches(args))
        {
            return BrowserCommand.Install(new DriverSetup(environment), error);
        }

        using var loggers = new TextWriterLoggerFactory(error, LogLevel.Warning);
        var host = DefaultServices.CreateHost(environment, error, loggers);
        return await host.RunAsync(args, environment, input, output, cancellationToken);
    }

    /// <summary>Runs the server.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="environment">The environment variables.</param>
    /// <param name="input">Protocol messages from the client.</param>
    /// <param name="output">Protocol messages to the client.</param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>The exit code.</returns>
    public async Task<int> RunAsync(
        IReadOnlyList<string> args,
        IEnvironmentVariables environment,
        Stream input,
        Stream output,
        CancellationToken cancellationToken)
    {
        McpSettings settings;
        ConnectionProfile profile;
        DataverseConnection connection;
        try
        {
            settings = SettingsParser.Parse(args, environment);
            profile = await _profiles.GetAsync(settings.ProfileName, cancellationToken);
            var request = new ConnectionRequest(settings.AllowWrite, settings.AllowProductionWrite);
            connection = await _connections.ConnectAsync(profile, request, cancellationToken);
        }
        catch (D365Exception exception)
        {
            await _error.WriteLineAsync(EnglishMessages.Default.Format(exception.Error).AsMemory(), cancellationToken);
            return ExitStartupFailed;
        }

        using (connection)
        using (var metadata = MetadataSetup.Create(settings, profile, _cacheDirectory, TimeProvider.System))
        {
            await using var browser = settings.Toolsets.Contains(Toolset.Screenshots) ? _browsers?.Invoke(profile, settings) : null;
            var screenshots = browser is null ? null : new ScreenshotAccess(browser, profile, settings, TimeProvider.System);
            var logger = _loggers.CreateLogger(DataverseMcpServer.Name);
            var options = DataverseMcpServer.CreateOptions(settings, connection, metadata, _audit, logger, profile.EnvironmentUrl.Host, screenshots);
            var transport = new StreamServerTransport(input, output, DataverseMcpServer.Name, _loggers);
            await using var server = McpServer.Create(transport, options, _loggers);
            await server.RunAsync(cancellationToken);
        }

        return ExitOk;
    }
}
