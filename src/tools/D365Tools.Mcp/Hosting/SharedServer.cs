// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Concurrent;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Writes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace D365Tools.Mcp.Hosting;

/// <summary>
/// The server state of a hosted process that serves many authenticated callers: one Dataverse connection and one
/// metadata cache for the process, and per caller a tool dispatcher with its own write safeguards (confirmation
/// token key, write rate limit) and an audit sink that stamps the caller. Clients of a hosted server cannot be asked
/// through elicitation, so write tools always use the confirmation token flow.
/// </summary>
public sealed class SharedServer : IDisposable
{
    /// <summary>Default number of callers whose state is kept before it is reset.</summary>
    public const int DefaultMaxCallers = 10_000;

    private readonly McpSettings _settings;
    private readonly DataverseConnection _connection;
    private readonly MetadataCache _metadata;
    private readonly IAuditSink _audit;
    private readonly ILogger _logger;
    private readonly string _environment;
    private readonly TimeProvider _time;
    private readonly int _maxCallers;
    private readonly ConcurrentDictionary<(string Caller, bool MayWrite), ToolDispatcher> _dispatchers = new();

    internal SharedServer(
        McpSettings settings,
        DataverseConnection connection,
        MetadataCache metadata,
        IAuditSink audit,
        ILogger logger,
        string environment,
        TimeProvider time,
        int maxCallers = DefaultMaxCallers)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCallers);
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _maxCallers = maxCallers;
    }

    /// <summary>Gets the number of callers whose state is currently kept.</summary>
    public int CallerCount => _dispatchers.Count;

    /// <summary>Creates the state for an open connection. The metadata never uses a disk cache in hosted mode.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="profile">The profile the connection was opened with.</param>
    /// <param name="connection">The connection; disposed with the server.</param>
    /// <param name="audit">Receives the audit entries of all callers.</param>
    /// <param name="logger">Receives redacted diagnostics.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The server state.</returns>
    public static SharedServer Create(
        McpSettings settings,
        ConnectionProfile profile,
        DataverseConnection connection,
        IAuditSink audit,
        ILogger logger,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(profile);
        return new SharedServer(
            settings, connection, MetadataSetup.Create(settings, profile, null, time), audit, logger, profile.EnvironmentUrl.Host, time);
    }

    /// <summary>Fills the options of one MCP request or session for a caller.</summary>
    /// <param name="options">The options to fill.</param>
    /// <param name="caller">The caller (Entra object id).</param>
    /// <param name="mayWrite">The caller holds the write permission; write tools still need the server settings.</param>
    public void Configure(McpServerOptions options, string caller, bool mayWrite)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(caller);
        if (_dispatchers.Count >= _maxCallers)
        {
            // Resetting only invalidates open confirmation tokens and rate windows; it never grants anything.
            _dispatchers.Clear();
        }

        var dispatcher = _dispatchers.GetOrAdd((caller, mayWrite), CreateDispatcher);
        DataverseMcpServer.Apply(options, _settings, _connection, _metadata, dispatcher, _ => NoConfirmationChannel.Instance);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _metadata.Dispose();
        _connection.Dispose();
    }

    private ToolDispatcher CreateDispatcher((string Caller, bool MayWrite) key)
    {
        var settings = _settings with { AllowWrite = _settings.AllowWrite && key.MayWrite };
        return new ToolDispatcher(
            DataverseMcpServer.AllTools(),
            _connection,
            settings,
            _metadata,
            new CallerAuditSink(_audit, key.Caller),
            _logger,
            _time,
            new WriteSession(settings, _environment, _time));
    }
}
