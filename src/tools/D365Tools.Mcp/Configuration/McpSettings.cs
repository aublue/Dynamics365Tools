// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Mcp.Safeguards;

namespace D365Tools.Mcp.Configuration;

/// <summary>The configuration of one MCP server process. Defaults are the safe choice.</summary>
public sealed record McpSettings
{
    /// <summary>Default maximum number of rows per call.</summary>
    public const int DefaultRowLimit = 50;

    /// <summary>Highest configurable row limit (Dataverse page size limit).</summary>
    public const int MaxRowLimit = 5000;

    /// <summary>Default response budget in characters.</summary>
    public const int DefaultResponseBudget = 20_000;

    /// <summary>Lowest configurable response budget.</summary>
    public const int MinResponseBudget = 1_000;

    /// <summary>Highest configurable response budget.</summary>
    public const int MaxResponseBudget = 1_000_000;

    /// <summary>Gets the name of the connection profile.</summary>
    public required string ProfileName { get; init; }

    /// <summary>Gets the enabled toolsets. Default: <see cref="Toolset.Data"/>.</summary>
    public IReadOnlySet<Toolset> Toolsets { get; init; } = new HashSet<Toolset> { Toolset.Data };

    /// <summary>Gets a value indicating whether write tools may be registered. Default: read-only.</summary>
    public bool AllowWrite { get; init; }

    /// <summary>Gets a value indicating whether write access to a production profile is allowed.</summary>
    public bool AllowProductionWrite { get; init; }

    /// <summary>Gets the maximum number of rows a single call returns.</summary>
    public int RowLimit { get; init; } = DefaultRowLimit;

    /// <summary>Gets the maximum size of a tool response in characters.</summary>
    public int ResponseBudget { get; init; } = DefaultResponseBudget;

    /// <summary>Gets the table and column access policy.</summary>
    public AccessPolicy Access { get; init; } = AccessPolicy.Default;
}
