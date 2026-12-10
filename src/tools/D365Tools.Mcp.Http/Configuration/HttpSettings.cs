// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Connection.Profiles;

namespace D365Tools.Mcp.Http.Configuration;

/// <summary>
/// The settings of the hosted server: inbound authentication, HTTP limits and the app-only Dataverse connection.
/// Contains no secrets; a client secret is only referenced (<c>env:NAME</c>).
/// </summary>
internal sealed record HttpSettings
{
    /// <summary>Default requests per caller and minute.</summary>
    public const int DefaultRateLimit = 120;

    /// <summary>Highest configurable requests per caller and minute.</summary>
    public const int MaxRateLimit = 10_000;

    /// <summary>Default maximum size of a request body in bytes (1 MiB).</summary>
    public const int DefaultMaxRequestBytes = 1_048_576;

    /// <summary>Lowest configurable request body size in bytes.</summary>
    public const int MinRequestBytes = 1_024;

    /// <summary>Highest configurable request body size in bytes (16 MiB).</summary>
    public const int MaxRequestBytes = 16_777_216;

    /// <summary>Default listening port.</summary>
    public const int DefaultPort = 8080;

    /// <summary>Gets the Entra tenant id whose tokens are accepted.</summary>
    public required string TenantId { get; init; }

    /// <summary>Gets the accepted token audiences (application id URI and/or client id of the server app).</summary>
    public required IReadOnlyList<string> Audiences { get; init; }

    /// <summary>Gets the Entra authority host, for example <c>https://login.microsoftonline.com/</c>.</summary>
    public required Uri AuthorityHost { get; init; }

    /// <summary>Gets the app role a caller must hold (app-only callers), if any.</summary>
    public string? RequiredRole { get; init; }

    /// <summary>Gets the delegated scope a caller must hold (user callers), if any.</summary>
    public string? RequiredScope { get; init; }

    /// <summary>Gets the app role that allows write tools for a caller, if any.</summary>
    public string? WriteRole { get; init; }

    /// <summary>Gets the maximum number of MCP requests per caller and minute.</summary>
    public int RateLimit { get; init; } = DefaultRateLimit;

    /// <summary>Gets the maximum request body size in bytes.</summary>
    public int MaxRequestBodyBytes { get; init; } = DefaultMaxRequestBytes;

    /// <summary>Gets the listening port.</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>Gets the public resource URI of the server for the protected resource metadata, if fixed.</summary>
    public Uri? Resource { get; init; }

    /// <summary>Gets the Dataverse environment URL.</summary>
    public required Uri DataverseUrl { get; init; }

    /// <summary>Gets the role of the Dataverse environment (drives the production write guard).</summary>
    public required EnvironmentType EnvironmentType { get; init; }

    /// <summary>Gets the app-only authentication settings of the Dataverse connection.</summary>
    public required AuthenticationSettings Authentication { get; init; }

    /// <summary>Gets the issuer of the authority for the tenant (v2.0 endpoint).</summary>
    public Uri Authority => new(AuthorityHost, TenantId + "/v2.0");
}
