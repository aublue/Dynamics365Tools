// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Connection.Dataverse;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// Decides which tools are registered at all. A tool needs its toolset to be enabled; a write tool additionally
/// needs <see cref="McpSettings.AllowWrite"/> and a session that may write (which, for production profiles, the
/// connection guard grants only with the explicit production flag). Tools that are not registered cannot be called.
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
        return settings.Toolsets.Contains(tool.Toolset) && (!tool.IsWrite || (settings.AllowWrite && capabilities.CanWrite));
    }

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
