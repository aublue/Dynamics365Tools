// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Structured logging for plug-ins: an event name plus named values, never translated text. Entries go to the
/// plug-in trace log and, when the platform provides it, to plug-in telemetry.
/// </summary>
public interface IPluginLog
{
    /// <summary>Writes an informational entry.</summary>
    /// <param name="eventName">A stable event name, for example <c>account.creditChecked</c>.</param>
    /// <param name="properties">The values of the entry.</param>
    void LogInformation(string eventName, params LogProperty[] properties);

    /// <summary>Writes a warning.</summary>
    /// <param name="eventName">A stable event name.</param>
    /// <param name="exception">The exception behind the warning, or null.</param>
    /// <param name="properties">The values of the entry.</param>
    void LogWarning(string eventName, Exception? exception, params LogProperty[] properties);

    /// <summary>Writes an error.</summary>
    /// <param name="eventName">A stable event name.</param>
    /// <param name="exception">The exception behind the error, or null.</param>
    /// <param name="properties">The values of the entry.</param>
    void LogError(string eventName, Exception? exception, params LogProperty[] properties);
}
