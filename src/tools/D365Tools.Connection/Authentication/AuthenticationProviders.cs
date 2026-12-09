// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Secrets;
using Microsoft.Extensions.Logging;

namespace D365Tools.Connection.Authentication;

/// <summary>Composition helper: one provider for every <see cref="Profiles.AuthenticationKind"/>.</summary>
public static class AuthenticationProviders
{
    /// <summary>Creates all built-in providers.</summary>
    /// <param name="clients">Builds the identity clients.</param>
    /// <param name="secrets">Resolves secret references.</param>
    /// <param name="certificates">Loads certificates.</param>
    /// <param name="environment">Supplies environment variables.</param>
    /// <param name="deviceCodes">Shows device codes.</param>
    /// <param name="logger">Receives provider warnings.</param>
    /// <returns>The providers, ready for <see cref="TokenProviderFactory"/>.</returns>
    public static IReadOnlyList<IAuthenticationProvider> CreateAll(
        IIdentityClientFactory clients,
        ISecretResolver secrets,
        ICertificateLoader certificates,
        IEnvironmentVariables environment,
        IDeviceCodePresenter deviceCodes,
        ILogger logger) =>
    [
        new ClientSecretAuthenticationProvider(clients, secrets),
        new CertificateAuthenticationProvider(clients, certificates),
        new FederatedCredentialAuthenticationProvider(clients, environment),
        new ManagedIdentityAuthenticationProvider(clients),
        new UsernamePasswordAuthenticationProvider(clients, secrets, logger),
        new InteractiveBrowserAuthenticationProvider(clients),
        new DeviceCodeAuthenticationProvider(clients, deviceCodes),
    ];
}
