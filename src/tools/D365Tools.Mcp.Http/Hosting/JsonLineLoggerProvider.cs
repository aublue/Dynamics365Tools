// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using D365Tools.Connection.Logging;
using Microsoft.Extensions.Logging;

namespace D365Tools.Mcp.Http.Hosting;

/// <summary>
/// Writes log entries as single JSON lines (time, level, category, event id, message, exception type and message)
/// for container log collection. Messages and exception messages are redacted; stack traces and scopes are never
/// written.
/// </summary>
internal sealed class JsonLineLoggerProvider : ILoggerProvider
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly TextWriter _writer;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();

    /// <summary>Creates the provider.</summary>
    /// <param name="writer">The target, usually standard output.</param>
    /// <param name="time">The clock.</param>
    public JsonLineLoggerProvider(TextWriter writer, TimeProvider time)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <inheritdoc/>
    public void Dispose()
    {
        // The writer belongs to the caller.
    }

    private void Write(string category, LogLevel level, EventId eventId, string message, Exception? exception)
    {
        var line = JsonSerializer.Serialize(new LogLine(
            _time.GetUtcNow(),
            level.ToString(),
            category,
            eventId.Id,
            SecretRedactor.Redact(message),
            exception is null ? null : SecretRedactor.Describe(exception)), Options);
        lock (_gate)
        {
            _writer.WriteLine(line);
            _writer.Flush();
        }
    }

    private sealed record LogLine(DateTimeOffset Time, string Level, string Category, int EventId, string Message, string? Exception);

    private sealed class Logger(JsonLineLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (IsEnabled(logLevel))
            {
                owner.Write(category, logLevel, eventId, formatter(state, exception), exception);
            }
        }
    }
}
