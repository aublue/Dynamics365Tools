// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using System.Text;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Writes structured entries to the tracing service as one line each (<c>level event name=value ...</c>) and, when
/// available, to plug-in telemetry as a message template with the values as arguments.
/// </summary>
public sealed class PluginLog : IPluginLog
{
    private readonly ITracingService _tracing;
    private readonly ILogger? _logger;

    /// <summary>Creates the log.</summary>
    /// <param name="tracing">The tracing service of the execution.</param>
    /// <param name="logger">The telemetry logger of the platform, or null when it is not available.</param>
    public PluginLog(ITracingService tracing, ILogger? logger)
    {
        _tracing = Guard.NotNull(tracing);
        _logger = logger;
    }

    /// <inheritdoc />
    public void LogInformation(string eventName, params LogProperty[] properties)
    {
        Write(LogLevel.Information, "info", eventName, null, properties);
    }

    /// <inheritdoc />
    public void LogWarning(string eventName, Exception? exception, params LogProperty[] properties)
    {
        Write(LogLevel.Warning, "warning", eventName, exception, properties);
    }

    /// <inheritdoc />
    public void LogError(string eventName, Exception? exception, params LogProperty[] properties)
    {
        Write(LogLevel.Error, "error", eventName, exception, properties);
    }

    /// <summary>Formats a trace line.</summary>
    /// <param name="level">The level label.</param>
    /// <param name="eventName">The event name.</param>
    /// <param name="exception">The exception, or null.</param>
    /// <param name="properties">The values.</param>
    /// <returns>The line.</returns>
    private static string FormatLine(string level, string eventName, Exception? exception, LogProperty[] properties)
    {
        var line = new StringBuilder(level).Append(' ').Append(eventName);
        foreach (var property in properties)
        {
            line.Append(' ').Append(property.Name).Append('=').Append(FormatValue(property.Value));
        }

        if (exception is not null)
        {
            line.Append('\n').Append(exception);
        }

        return line.ToString();
    }

    /// <summary>Builds the telemetry message template, for example <c>event name={name}</c>.</summary>
    /// <param name="eventName">The event name.</param>
    /// <param name="properties">The values.</param>
    /// <returns>The template.</returns>
    private static string FormatTemplate(string eventName, LogProperty[] properties)
    {
        var template = new StringBuilder(eventName);
        foreach (var property in properties)
        {
            template.Append(' ').Append(property.Name).Append("={").Append(property.Name).Append('}');
        }

        return template.ToString();
    }

    private static string? FormatValue(object? value)
    {
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static object?[] Values(LogProperty[] properties)
    {
        return Array.ConvertAll(properties, property => property.Value);
    }

    private void Write(LogLevel level, string label, string eventName, Exception? exception, LogProperty[]? properties)
    {
        var name = Guard.NotNullOrEmpty(eventName);
        var values = properties ?? Array.Empty<LogProperty>();
        _tracing.Trace("{0}", FormatLine(label, name, exception, values));
        _logger?.Log(level, exception!, FormatTemplate(name, values), Values(values)!);
    }
}
