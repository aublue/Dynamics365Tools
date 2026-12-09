// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Connection.Logging;
using Microsoft.Extensions.Logging;

namespace D365Tools.Mcp.Hosting;

/// <summary>
/// Writes log lines (<c>level category: message</c>) to a text writer, in practice standard error, because standard
/// output carries the protocol. Every line passes <see cref="SecretRedactor"/>; exceptions are reduced to their
/// redacted type and message.
/// </summary>
public sealed class TextWriterLoggerFactory : ILoggerFactory
{
    private readonly TextWriter _writer;
    private readonly LogLevel _minimum;
    private readonly object _gate = new();

    /// <summary>Creates the factory.</summary>
    /// <param name="writer">The target.</param>
    /// <param name="minimum">The lowest level that is written.</param>
    public TextWriterLoggerFactory(TextWriter writer, LogLevel minimum)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _minimum = minimum;
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <inheritdoc/>
    public void AddProvider(ILoggerProvider provider)
    {
        // Single fixed target; providers are not supported.
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // The writer belongs to the caller.
    }

    private void Write(LogLevel level, string category, string message)
    {
        lock (_gate)
        {
            _writer.WriteLine(level.ToString().ToLowerInvariant() + " " + category + ": " + message);
            _writer.Flush();
        }
    }

    private sealed class Logger(TextWriterLoggerFactory owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= owner._minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = SecretRedactor.Redact(formatter(state, exception));
            owner.Write(logLevel, category, exception is null ? message : message + " | " + SecretRedactor.Describe(exception));
        }
    }
}
