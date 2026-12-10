// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Logging;
using D365Tools.Mcp.Errors;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace D365Tools.Mcp.Writes;

/// <summary>The answer of the user to a confirmation dialog.</summary>
/// <remarks>The default value is <see cref="Declined"/>, the safe answer.</remarks>
internal enum ConfirmationAnswer
{
    /// <summary>The user declined or dismissed the dialog.</summary>
    Declined,

    /// <summary>The client cannot ask the user; fall back to a confirmation token.</summary>
    Unavailable,

    /// <summary>The user approved the change.</summary>
    Accepted,
}

/// <summary>Asks the user (not the agent) to approve a change.</summary>
internal interface IConfirmationChannel
{
    /// <summary>Asks for approval.</summary>
    /// <param name="message">The text of the dialog, including the change set.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    Task<ConfirmationAnswer> AskAsync(string message, CancellationToken cancellationToken);
}

/// <summary>A channel for clients without elicitation: always <see cref="ConfirmationAnswer.Unavailable"/>.</summary>
internal sealed class NoConfirmationChannel : IConfirmationChannel
{
    private NoConfirmationChannel()
    {
    }

    /// <summary>Gets the instance.</summary>
    public static NoConfirmationChannel Instance { get; } = new();

    public Task<ConfirmationAnswer> AskAsync(string message, CancellationToken cancellationToken) =>
        Task.FromResult(ConfirmationAnswer.Unavailable);
}

/// <summary>
/// Asks through MCP form elicitation with a single required yes/no field. Only an accepted dialog with the field set
/// to <see langword="true"/> approves. A client without form elicitation, or a failing elicitation request, yields
/// <see cref="ConfirmationAnswer.Unavailable"/>, so the tool falls back to the token flow.
/// </summary>
internal sealed partial class ElicitationChannel : IConfirmationChannel
{
    /// <summary>The name of the yes/no field.</summary>
    public const string ConfirmField = "confirm";

    private const string AcceptAction = "accept";

    private readonly ClientCapabilities? _capabilities;
    private readonly Func<ElicitRequestParams, CancellationToken, ValueTask<ElicitResult>> _elicit;
    private readonly ILogger _logger;

    public ElicitationChannel(
        ClientCapabilities? capabilities,
        Func<ElicitRequestParams, CancellationToken, ValueTask<ElicitResult>> elicit,
        ILogger logger)
    {
        _capabilities = capabilities;
        _elicit = elicit ?? throw new ArgumentNullException(nameof(elicit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Creates the channel of a server session.</summary>
    /// <param name="server">The server.</param>
    /// <param name="logger">Receives redacted diagnostics.</param>
    /// <returns>The channel.</returns>
    public static ElicitationChannel For(McpServer server, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(server);
        return new ElicitationChannel(server.ClientCapabilities, server.ElicitAsync, logger);
    }

    /// <summary>Returns whether the client supports form elicitation (an empty capability means form).</summary>
    public bool SupportsForms => _capabilities?.Elicitation is { } elicitation && (elicitation.Form is not null || elicitation.Url is null);

    public async Task<ConfirmationAnswer> AskAsync(string message, CancellationToken cancellationToken)
    {
        if (!SupportsForms)
        {
            return ConfirmationAnswer.Unavailable;
        }

        try
        {
            var result = await _elicit(Request(message), cancellationToken);
            return IsApproved(result) ? ConfirmationAnswer.Accepted : ConfirmationAnswer.Declined;
        }
        catch (McpException exception)
        {
            LogElicitationFailed(_logger, SecretRedactor.Describe(exception));
            return ConfirmationAnswer.Unavailable;
        }
    }

    private static bool IsApproved(ElicitResult result) =>
        result.Action == AcceptAction
        && result.Content is { } content
        && content.TryGetValue(ConfirmField, out var value)
        && value.ValueKind == JsonValueKind.True;

    private static ElicitRequestParams Request(string message) => new()
    {
        Message = message,
        RequestedSchema = new ElicitRequestParams.RequestSchema
        {
            Properties = { [ConfirmField] = new ElicitRequestParams.BooleanSchema { Title = EnglishMessages.Default.Text(McpTextKeys.ConfirmField), Default = false } },
            Required = [ConfirmField],
        },
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Elicitation failed, falling back to a confirmation token: {Details}")]
    private static partial void LogElicitationFailed(ILogger logger, string details);
}
