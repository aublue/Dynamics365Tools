// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.Extensions.Logging;

namespace D365Tools.Cli;

/// <summary>Writes warnings (and with <c>--verbose</c> everything from debug up) to standard error.</summary>
internal sealed class StderrLoggerProvider : ILoggerProvider
{
    private readonly CliStreams _streams;
    private readonly CliRuntime _runtime;

    /// <summary>Creates the provider.</summary>
    /// <param name="streams">The writers.</param>
    /// <param name="runtime">The settings of the current run.</param>
    public StderrLoggerProvider(CliStreams streams, CliRuntime runtime)
    {
        _streams = streams;
        _runtime = runtime;
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new StderrLogger(this);

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private bool Enabled(LogLevel level) =>
        level != LogLevel.None && (level >= LogLevel.Warning || (_runtime.Settings.Verbose && level >= LogLevel.Debug));

    private sealed class StderrLogger : ILogger
    {
        private readonly StderrLoggerProvider _owner;

        public StderrLogger(StderrLoggerProvider owner)
        {
            _owner = owner;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => _owner.Enabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                _owner._streams.Error.WriteLine($"{logLevel.ToString().ToLowerInvariant()}: {formatter(state, exception)}");
            }
        }
    }
}
