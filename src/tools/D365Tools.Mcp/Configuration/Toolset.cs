// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Mcp.Configuration;

/// <summary>A group of tools that is switched on or off as a whole, because every tool description costs context.</summary>
public enum Toolset
{
    /// <summary>Record access: retrieve, query, identity of the signed-in user, and the write tools (only with write access).</summary>
    Data,

    /// <summary>Table, column, choice and relationship metadata, plus the schema resources.</summary>
    Metadata,

    /// <summary>Read-only developer diagnostics: identity, solutions and plug-in trace logs.</summary>
    Dev,

    /// <summary>
    /// Customizing of the Dev environment: table ribbons, localized labels of columns and choices, external values
    /// of options, system views and forms. The writing tools need write access and are only offered for Dev profiles.
    /// </summary>
    Customizing,

    /// <summary>
    /// Screenshots of pages of the environment in a headless browser, for documentation. Read-only; needs the browser
    /// (<c>d365tools-mcp browser install</c>) and, for now, a profile with Windows authentication.
    /// </summary>
    Screenshots,
}
