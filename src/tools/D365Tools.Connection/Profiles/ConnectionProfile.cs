// SPDX-License-Identifier: AGPL-3.0-only

using System;

namespace D365Tools.Connection.Profiles;

/// <summary>A named connection to one Dataverse environment. Contains no secrets.</summary>
public sealed record ConnectionProfile
{
    /// <summary>Gets the unique profile name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the environment URL, for example <c>https://contoso.crm4.dynamics.com/</c>.</summary>
    public required Uri EnvironmentUrl { get; init; }

    /// <summary>Gets the role of the environment.</summary>
    public required EnvironmentType EnvironmentType { get; init; }

    /// <summary>Gets the sign-in parameters.</summary>
    public required AuthenticationSettings Authentication { get; init; }
}
