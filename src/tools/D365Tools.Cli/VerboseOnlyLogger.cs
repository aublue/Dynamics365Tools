// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.Extensions.Logging;

namespace D365Tools.Cli;

/// <summary>
/// Passes messages of a chatty third-party component (the Dataverse client) on only with <c>--verbose</c>. Without it
/// a failed connection is reported once, as a keyed error, instead of as a client trace.
/// </summary>
internal sealed class VerboseOnlyLogger : ILogger
{
    private readonly ILogger _inner;
    private readonly CliRuntime _runtime;

    /// <summary>Creates the wrapper.</summary>
    /// <param name="inner">The (redacting) logger that receives the messages.</param>
    /// <param name="runtime">The settings of the current run.</param>
    public VerboseOnlyLogger(ILogger inner, CliRuntime runtime)
    {
        _inner = inner;
        _runtime = runtime;
    }

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => _runtime.Settings.Verbose ? _inner.BeginScope(state) : null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => _runtime.Settings.Verbose && _inner.IsEnabled(logLevel);

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            _inner.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}
