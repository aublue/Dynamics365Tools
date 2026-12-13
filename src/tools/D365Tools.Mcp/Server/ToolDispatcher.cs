// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Logging;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Tools;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

namespace D365Tools.Mcp.Server;

/// <summary>
/// Lists the enabled tools and runs calls: each call gets its own roundtrip counter, every outcome is audited, and
/// every failure becomes a tool error with an error key and an English message.
/// </summary>
internal sealed partial class ToolDispatcher
{
    private readonly IReadOnlyDictionary<string, IMcpTool> _tools;
    private readonly DataverseConnection _connection;
    private readonly McpSettings _settings;
    private readonly IAuditSink _audit;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly RecordFormatter _formatter;
    private readonly MetadataCache _metadata;
    private readonly WriteSession _writes;
    private readonly ScreenshotAccess? _screenshots;

    public ToolDispatcher(
        IEnumerable<IMcpTool> tools,
        DataverseConnection connection,
        McpSettings settings,
        MetadataCache metadata,
        IAuditSink audit,
        ILogger logger,
        TimeProvider time,
        WriteSession writes,
        ScreenshotAccess? screenshots = null)
    {
        _screenshots = screenshots;
        _writes = writes ?? throw new ArgumentNullException(nameof(writes));
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _tools = ToolEnablement.Select(tools, settings, connection.Capabilities);
        _formatter = new RecordFormatter(settings.Access);
    }

    /// <summary>Gets the names of the enabled tools.</summary>
    public IEnumerable<string> ToolNames => _tools.Keys;

    public ListToolsResult List() =>
        new() { Tools = [.. _tools.Values.Select(tool => tool.Descriptor.Definition).OrderBy(tool => tool.Name, StringComparer.Ordinal)] };

    /// <summary>Runs a call for a client that cannot be asked for confirmations.</summary>
    public ValueTask<CallToolResult> CallAsync(
        string name,
        IEnumerable<KeyValuePair<string, JsonElement>>? arguments,
        CancellationToken cancellationToken) =>
        CallAsync(name, arguments, NoConfirmationChannel.Instance, cancellationToken);

    /// <summary>Runs a call; write tools may ask the user through <paramref name="confirmation"/>.</summary>
    public async ValueTask<CallToolResult> CallAsync(
        string name,
        IEnumerable<KeyValuePair<string, JsonElement>>? arguments,
        IConfirmationChannel confirmation,
        CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        var reader = new OrganizationServiceReader(_connection.Service);
        var writeAudit = new WriteAudit();
        try
        {
            var tool = _tools.GetValueOrDefault(name)
                ?? throw new D365Exception(McpErrorKeys.ToolUnknown, new Runtime.I18n.TranslationArgument("tool", name));
            var write = tool.Descriptor.IsWrite ? new WriteAccess(reader, _writes, confirmation, writeAudit) : null;
            var context = new ToolContext(reader, _settings, _connection.ProfileName, _connection.Capabilities, _formatter, _metadata, write)
            {
                Screenshots = _screenshots,
            };
            var result = await tool.ExecuteAsync(new ToolArguments(arguments), context, cancellationToken);
            Audit(name, "ok", null, result, writeAudit, reader, started);
            return Success(result);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var error = ErrorMapper.Map(exception);
            LogToolFailed(_logger, name, error.ErrorCode, SecretRedactor.Describe(exception));
            Audit(name, "error", error.ErrorCode, null, writeAudit, reader, started);
            return Failure(error);
        }
    }

    private void Audit(
        string tool,
        string outcome,
        string? error,
        ToolResult? result,
        WriteAudit write,
        OrganizationServiceReader reader,
        long started) =>
        _audit.Write(new AuditEntry(
            _time.GetUtcNow(),
            tool,
            _connection.ProfileName,
            outcome,
            error,
            result?.Table ?? write.Table,
            result?.Rows,
            result?.Truncated ?? false,
            reader.Roundtrips,
            (long)_time.GetElapsedTime(started).TotalMilliseconds,
            write.Operation,
            write.Id,
            write.Columns,
            write.Stage,
            write.Confirmation));

    private static readonly HashSet<Runtime.I18n.TranslationKey> RetryKeys = [McpErrorKeys.Throttled, McpErrorKeys.WriteRateLimited, McpErrorKeys.ScreenshotRateLimited];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tool {Tool} failed with {Error}: {Details}")]
    private static partial void LogToolFailed(ILogger logger, string tool, string error, string details);

    private static CallToolResult Success(ToolResult result)
    {
        var text = new TextContentBlock { Text = McpJson.Text(result.Payload) };
        return new() { Content = result.Image is { } image ? [text, ImageContentBlock.FromBytes(image, "image/png")] : [text] };
    }

    private static CallToolResult Failure(D365Error error)
    {
        var details = new JsonObject
        {
            ["code"] = error.ErrorCode,
            ["message"] = EnglishMessages.Default.Format(error),
        };
        if (RetryKeys.Contains(error.Key) && error.Arguments.TryGetValue("seconds", out var seconds))
        {
            details["retryAfterSeconds"] = JsonValue.Create((int)seconds!);
        }

        if (error.Arguments.TryGetValue(QueryValidator.SuggestionsArgument, out var suggestions))
        {
            details["suggestions"] = new JsonArray([.. ((string)suggestions!).Split(", ").Select(name => (JsonNode)JsonValue.Create(name))]);
        }

        return new CallToolResult
        {
            IsError = true,
            Content = [new TextContentBlock { Text = McpJson.Text(new JsonObject { ["error"] = details }) }],
        };
    }
}
