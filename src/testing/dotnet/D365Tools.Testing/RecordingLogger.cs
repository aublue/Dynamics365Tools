// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Testing;

/// <summary>One recorded log call.</summary>
/// <param name="Level">The log level.</param>
/// <param name="EventId">The event id.</param>
/// <param name="Exception">The logged exception, if any.</param>
/// <param name="Message">The message template or formatted message, as passed.</param>
/// <param name="Args">The message arguments, as passed.</param>
public sealed record LogEntry(LogLevel Level, EventId? EventId, Exception? Exception, string Message, object?[] Args);

/// <summary>One recorded metric.</summary>
/// <param name="Name">The metric name.</param>
/// <param name="Value">The metric value.</param>
/// <param name="Properties">The properties sent with the metric, or null.</param>
public sealed record MetricEntry(string Name, long Value, IReadOnlyDictionary<string, string>? Properties);

/// <summary>A plug-in telemetry logger that records every call instead of sending it anywhere.</summary>
public sealed class RecordingLogger : ILogger
{
    private readonly List<LogEntry> _entries = new List<LogEntry>();
    private readonly List<MetricEntry> _metrics = new List<MetricEntry>();
    private readonly Dictionary<string, string> _properties = new Dictionary<string, string>();

    /// <summary>Gets the recorded log calls in order.</summary>
    public IReadOnlyList<LogEntry> Entries => _entries;

    /// <summary>Gets the recorded metrics in order.</summary>
    public IReadOnlyList<MetricEntry> Metrics => _metrics;

    /// <summary>Gets the custom properties added through <see cref="AddCustomProperty"/>.</summary>
    public IReadOnlyDictionary<string, string> CustomProperties => _properties;

    /// <summary>Gets the names of the operations run through <see cref="Execute"/> and <see cref="ExecuteAsync"/>.</summary>
    public IReadOnlyList<string> ExecutedOperations => _operations;

    private readonly List<string> _operations = new List<string>();

    /// <summary>Returns the recorded entries of one level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The matching entries.</returns>
    public IReadOnlyList<LogEntry> At(LogLevel level)
    {
        return _entries.Where(entry => entry.Level == level).ToList();
    }

    /// <inheritdoc />
    public void AddCustomProperty(string propertyName, string propertyValue)
    {
        _properties[propertyName] = propertyValue;
    }

    /// <inheritdoc />
    public IDisposable BeginScope<TState>(TState state)
    {
        return NoScope.Instance;
    }

    /// <inheritdoc />
    public IDisposable BeginScope(string messageFormat, params object[] args)
    {
        return NoScope.Instance;
    }

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc />
    public void Execute(string activityName, Action action, IEnumerable<KeyValuePair<string, string>> additionalCustomProperties = null!)
    {
        _operations.Add(activityName);
        Guard.NotNull(action)();
    }

    /// <inheritdoc />
    public Task ExecuteAsync(string activityName, Func<Task> action, IEnumerable<KeyValuePair<string, string>> additionalCustomProperties = null!)
    {
        _operations.Add(activityName);
        return Guard.NotNull(action)();
    }

    /// <inheritdoc />
    public void LogMetric(string metricName, long value)
    {
        _metrics.Add(new MetricEntry(metricName, value, null));
    }

    /// <inheritdoc />
    public void LogMetric(string metricName, IDictionary<string, string> metricDimensions, long value)
    {
        _metrics.Add(new MetricEntry(metricName, value, new Dictionary<string, string>(metricDimensions)));
    }

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        var message = formatter is null ? state?.ToString() : formatter(state, exception);
        Record(logLevel, eventId, exception, message ?? string.Empty, Array.Empty<object>());
    }

    /// <inheritdoc />
    public void Log(LogLevel logLevel, EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(logLevel, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void Log(LogLevel logLevel, EventId eventId, string message, params object[] args)
    {
        Record(logLevel, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void Log(LogLevel logLevel, Exception exception, string message, params object[] args)
    {
        Record(logLevel, null, exception, message, args);
    }

    /// <inheritdoc />
    public void Log(LogLevel logLevel, string message, params object[] args)
    {
        Record(logLevel, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogTrace(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Trace, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogTrace(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Trace, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogTrace(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Trace, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogTrace(string message, params object[] args)
    {
        Record(LogLevel.Trace, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogDebug(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Debug, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogDebug(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Debug, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogDebug(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Debug, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogDebug(string message, params object[] args)
    {
        Record(LogLevel.Debug, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogInformation(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Information, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogInformation(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Information, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogInformation(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Information, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogInformation(string message, params object[] args)
    {
        Record(LogLevel.Information, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogWarning(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Warning, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogWarning(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Warning, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogWarning(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Warning, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogWarning(string message, params object[] args)
    {
        Record(LogLevel.Warning, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogError(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Error, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogError(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Error, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogError(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Error, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogError(string message, params object[] args)
    {
        Record(LogLevel.Error, null, null, message, args);
    }

    /// <inheritdoc />
    public void LogCritical(EventId eventId, Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Critical, eventId, exception, message, args);
    }

    /// <inheritdoc />
    public void LogCritical(EventId eventId, string message, params object[] args)
    {
        Record(LogLevel.Critical, eventId, null, message, args);
    }

    /// <inheritdoc />
    public void LogCritical(Exception exception, string message, params object[] args)
    {
        Record(LogLevel.Critical, null, exception, message, args);
    }

    /// <inheritdoc />
    public void LogCritical(string message, params object[] args)
    {
        Record(LogLevel.Critical, null, null, message, args);
    }

    private void Record(LogLevel level, EventId? eventId, Exception? exception, string message, object?[]? args)
    {
        _entries.Add(new LogEntry(level, eventId, exception, message, args ?? Array.Empty<object>()));
    }

    private sealed class NoScope : IDisposable
    {
        public static readonly NoScope Instance = new NoScope();

        public void Dispose()
        {
        }
    }
}
