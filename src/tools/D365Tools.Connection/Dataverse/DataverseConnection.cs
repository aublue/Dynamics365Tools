// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Connection.Dataverse;

/// <summary>A ready, authenticated Dataverse session. Disposing it disposes the service client.</summary>
public sealed class DataverseConnection : IDisposable
{
    /// <summary>Creates the connection.</summary>
    /// <param name="profileName">The name of the profile it was created from.</param>
    /// <param name="capabilities">What the session may do.</param>
    /// <param name="service">The service.</param>
    public DataverseConnection(string profileName, ConnectionCapabilities capabilities, IOrganizationServiceAsync2 service)
    {
        ProfileName = profileName ?? throw new ArgumentNullException(nameof(profileName));
        Capabilities = capabilities ?? throw new ArgumentNullException(nameof(capabilities));
        Service = service ?? throw new ArgumentNullException(nameof(service));
    }

    /// <summary>Gets the name of the profile.</summary>
    public string ProfileName { get; }

    /// <summary>Gets what the session may do.</summary>
    public ConnectionCapabilities Capabilities { get; }

    /// <summary>Gets the organization service.</summary>
    public IOrganizationServiceAsync2 Service { get; }

    /// <inheritdoc/>
    public void Dispose() => (Service as IDisposable)?.Dispose();
}
