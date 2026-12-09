// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.Extensions.Logging;

namespace D365Tools.Connection.Logging;

/// <summary>
/// Wraps a logger for third-party components (for example the Dataverse client) whose messages are not under our
/// control. Every message is formatted, redacted with <see cref="SecretRedactor"/> and forwarded as plain text;
/// exceptions are reduced to their redacted type and message.
/// </summary>
public sealed class RedactingLogger : ILogger
{
    private readonly ILogger _inner;

    /// <summary>Creates the wrapper.</summary>
    /// <param name="inner">The logger that receives the redacted messages.</param>
    public RedactingLogger(ILogger inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => _inner.BeginScope(SecretRedactor.Redact(state.ToString()));

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => _inner.IsEnabled(logLevel);

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!_inner.IsEnabled(logLevel))
        {
            return;
        }

        var message = SecretRedactor.Redact(formatter(state, exception));
        var text = exception is null ? message : message + " | " + SecretRedactor.Describe(exception);
        _inner.Log(logLevel, eventId, text, null, static (value, _) => value);
    }
}
