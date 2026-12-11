// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// Decides which tools are registered at all. A tool needs its toolset to be enabled; a write tool additionally
/// needs <see cref="McpSettings.AllowWrite"/> and a session that may write; for production profiles also
/// <see cref="McpSettings.AllowProductionWrite"/> (checked here and by the connection guard). Tools that are not
/// registered cannot be called.
/// </summary>
internal static class ToolEnablement
{
    /// <summary>Returns whether a tool is offered.</summary>
    /// <param name="tool">The tool descriptor.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="capabilities">What the session may do.</param>
    /// <returns><see langword="true"/> when the tool is registered.</returns>
    public static bool IsEnabled(ToolDescriptor tool, McpSettings settings, ConnectionCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capabilities);
        var offered = settings.Toolsets.Contains(tool.Toolset) || (tool.AlsoIn is { } other && settings.Toolsets.Contains(other));
        return offered && (!tool.IsWrite || MayWrite(settings, capabilities)) && (!tool.DevOnly || IsDev(capabilities));
    }

    /// <summary>Returns whether the settings and the session allow writes at all.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="capabilities">What the session may do.</param>
    /// <returns><see langword="true"/> when writes are allowed.</returns>
    public static bool MayWrite(McpSettings settings, ConnectionCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capabilities);
        return settings.AllowWrite && capabilities.CanWrite && (!capabilities.IsProduction || settings.AllowProductionWrite);
    }

    /// <summary>Returns whether the session's environment is a Dev environment (customizing writes are Dev only).</summary>
    /// <param name="capabilities">What the session may do.</param>
    /// <returns><see langword="true"/> for Dev.</returns>
    public static bool IsDev(ConnectionCapabilities capabilities) => capabilities.EnvironmentType == EnvironmentType.Dev;

    /// <summary>Filters tools to the enabled ones, keyed by name.</summary>
    /// <param name="tools">All tools.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="capabilities">What the session may do.</param>
    /// <returns>The enabled tools.</returns>
    public static IReadOnlyDictionary<string, IMcpTool> Select(
        IEnumerable<IMcpTool> tools,
        McpSettings settings,
        ConnectionCapabilities capabilities) =>
        tools.Where(tool => IsEnabled(tool.Descriptor, settings, capabilities))
            .ToDictionary(tool => tool.Descriptor.Name, StringComparer.Ordinal);
}
