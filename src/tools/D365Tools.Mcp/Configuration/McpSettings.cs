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

    /// <summary>Default lifetime of cached metadata in seconds.</summary>
    public const int DefaultMetadataTtl = 900;

    /// <summary>Highest configurable metadata lifetime in seconds (one day).</summary>
    public const int MaxMetadataTtl = 86_400;

    /// <summary>Default maximum number of executed writes per session and minute.</summary>
    public const int DefaultWriteRateLimit = 30;

    /// <summary>Highest configurable number of executed writes per session and minute.</summary>
    public const int MaxWriteRateLimit = 600;

    /// <summary>Default size limit of a screenshot in a tool response, in bytes of PNG.</summary>
    public const int DefaultScreenshotBudget = 800_000;

    /// <summary>Lowest configurable screenshot size limit.</summary>
    public const int MinScreenshotBudget = 50_000;

    /// <summary>Highest configurable screenshot size limit.</summary>
    public const int MaxScreenshotBudget = 5_000_000;

    /// <summary>Default maximum number of screenshots per session and minute.</summary>
    public const int DefaultScreenshotRateLimit = 10;

    /// <summary>Highest configurable number of screenshots per session and minute.</summary>
    public const int MaxScreenshotRateLimit = 120;

    /// <summary>Default idle time in seconds after which the screenshot browser closes.</summary>
    public const int DefaultBrowserIdleTimeout = 300;

    /// <summary>Default memory limit of the screenshot browser in megabytes.</summary>
    public const int DefaultBrowserMemoryLimit = 1536;

    /// <summary>Gets the name of the connection profile.</summary>
    public required string ProfileName { get; init; }

    /// <summary>Gets the enabled toolsets. Default: <see cref="Toolset.Data"/>.</summary>
    public IReadOnlySet<Toolset> Toolsets { get; init; } = new HashSet<Toolset> { Toolset.Data };

    /// <summary>Gets a value indicating whether write tools may be registered. Default: read-only.</summary>
    public bool AllowWrite { get; init; }

    /// <summary>Gets a value indicating whether write access to a production profile is allowed.</summary>
    public bool AllowProductionWrite { get; init; }

    /// <summary>Gets the maximum number of executed writes per session within any minute.</summary>
    public int WriteRateLimit { get; init; } = DefaultWriteRateLimit;

    /// <summary>Gets the maximum number of rows a single call returns.</summary>
    public int RowLimit { get; init; } = DefaultRowLimit;

    /// <summary>Gets the maximum size of a tool response in characters.</summary>
    public int ResponseBudget { get; init; } = DefaultResponseBudget;

    /// <summary>Gets the table and column access policy.</summary>
    public AccessPolicy Access { get; init; } = AccessPolicy.Default;

    /// <summary>
    /// Gets the folder of a local metadata snapshot. When set, metadata comes from the snapshot instead of the
    /// environment. Default: live metadata.
    /// </summary>
    public string? MetadataSnapshot { get; init; }

    /// <summary>Gets how long cached metadata is used before it is refreshed, in seconds.</summary>
    public int MetadataTtl { get; init; } = DefaultMetadataTtl;

    /// <summary>Gets a value indicating whether live metadata is also cached on disk. Default: memory only.</summary>
    public bool MetadataDiskCache { get; init; }

    /// <summary>Gets a value indicating whether queries are checked against the metadata before they run.</summary>
    public bool ValidateQueries { get; init; } = true;

    /// <summary>Gets the project folder that saved screenshots go to (below <c>docs/screenshots</c>). Default: no saving.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>Gets the size limit of a screenshot in a tool response, in bytes of PNG; larger images are scaled down.</summary>
    public int ScreenshotBudget { get; init; } = DefaultScreenshotBudget;

    /// <summary>Gets the maximum number of screenshots per session within any minute.</summary>
    public int ScreenshotRateLimit { get; init; } = DefaultScreenshotRateLimit;

    /// <summary>Gets a value indicating whether screenshots of production environments are allowed.</summary>
    public bool AllowProductionScreenshots { get; init; }

    /// <summary>Gets the address the browser connects to instead of resolving the environment host (labs without DNS).</summary>
    public System.Net.IPAddress? BrowserHostAddress { get; init; }

    /// <summary>Gets the idle time in seconds after which the screenshot browser closes.</summary>
    public int BrowserIdleTimeout { get; init; } = DefaultBrowserIdleTimeout;

    /// <summary>Gets the memory limit of the screenshot browser in megabytes; above it the browser restarts.</summary>
    public int BrowserMemoryLimit { get; init; } = DefaultBrowserMemoryLimit;
}
