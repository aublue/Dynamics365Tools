// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Dataverse;

/// <summary>What a tool may request for a session.</summary>
/// <param name="Write">The session needs write access. Default: read-only.</param>
/// <param name="AllowProductionWrite">Explicitly allows write access to a <see cref="EnvironmentType.Prod"/> profile.</param>
public sealed record ConnectionRequest(bool Write = false, bool AllowProductionWrite = false)
{
    /// <summary>Gets a read-only request.</summary>
    public static ConnectionRequest ReadOnly { get; } = new();
}

/// <summary>What a session may do. Tools check <see cref="CanWrite"/> before any write.</summary>
/// <param name="EnvironmentType">The role of the environment.</param>
/// <param name="CanWrite">The session may write.</param>
public sealed record ConnectionCapabilities(EnvironmentType EnvironmentType, bool CanWrite)
{
    /// <summary>Gets a value indicating whether the environment is production.</summary>
    public bool IsProduction => EnvironmentType == EnvironmentType.Prod;

    /// <summary>
    /// Resolves the capabilities of a request: write access is granted when requested, and for production
    /// profiles only together with <see cref="ConnectionRequest.AllowProductionWrite"/>.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="request">The request.</param>
    /// <returns>The capabilities.</returns>
    /// <exception cref="D365Exception">Write access to production was requested without the allow flag (<see cref="ConnectionErrorKeys.ProductionWriteNotAllowed"/>).</exception>
    public static ConnectionCapabilities Resolve(ConnectionProfile profile, ConnectionRequest request)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(request);
        var capabilities = new ConnectionCapabilities(profile.EnvironmentType, request.Write);
        if (capabilities is { IsProduction: true, CanWrite: true } && !request.AllowProductionWrite)
        {
            throw new D365Exception(ConnectionErrorKeys.ProductionWriteNotAllowed, new TranslationArgument("name", profile.Name));
        }

        return capabilities;
    }
}
