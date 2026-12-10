// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Mcp.Configuration;

/// <summary>A group of tools that is switched on or off as a whole, because every tool description costs context.</summary>
public enum Toolset
{
    /// <summary>Record access: retrieve, query, identity of the signed-in user.</summary>
    Data,

    /// <summary>Table, column, choice and relationship metadata, plus the schema resources.</summary>
    Metadata,

    /// <summary>Developer diagnostics such as solutions, plug-in steps and trace logs (no tools yet).</summary>
    Dev,
}
