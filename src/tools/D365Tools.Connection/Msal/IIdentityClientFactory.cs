// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Msal;

/// <summary>
/// The narrow seam between the authentication providers and the identity library (MSAL). Providers map profile
/// settings onto these calls; the implementation (<see cref="MsalIdentityClientFactory"/>) builds the MSAL clients.
/// </summary>
public interface IIdentityClientFactory
{
    /// <summary>Creates an app-only client that proves its identity with a client secret.</summary>
    /// <param name="app">The app registration.</param>
    /// <param name="secret">The client secret.</param>
    /// <returns>A token provider for the app.</returns>
    ITokenProvider CreateWithSecret(AppRegistration app, string secret);

    /// <summary>Creates an app-only client that proves its identity with a certificate.</summary>
    /// <param name="app">The app registration.</param>
    /// <param name="certificate">The certificate including its private key.</param>
    /// <returns>A token provider for the app.</returns>
    ITokenProvider CreateWithCertificate(AppRegistration app, X509Certificate2 certificate);

    /// <summary>Creates an app-only client that proves its identity with a federated assertion (a JWT from another issuer).</summary>
    /// <param name="app">The app registration.</param>
    /// <param name="assertion">Returns a current assertion; called whenever a new token is needed.</param>
    /// <returns>A token provider for the app.</returns>
    ITokenProvider CreateWithAssertion(AppRegistration app, Func<CancellationToken, Task<string>> assertion);

    /// <summary>Creates a client for the managed identity of the hosting Azure resource.</summary>
    /// <param name="userAssignedClientId">The client id of a user-assigned identity; <see langword="null"/> for the system-assigned identity.</param>
    /// <returns>A token provider for the identity.</returns>
    ITokenProvider CreateForManagedIdentity(string? userAssignedClientId);

    /// <summary>Creates a public client for user sign-ins, with the persistent token cache attached.</summary>
    /// <param name="app">The app registration.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user client.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The token cache cannot be persisted (<see cref="ConnectionErrorKeys.KeyringUnavailable"/>).</exception>
    Task<IUserClient> CreateUserClientAsync(AppRegistration app, CancellationToken cancellationToken);
}

/// <summary>An Entra app registration.</summary>
/// <param name="TenantId">The tenant id or domain, or <c>organizations</c>.</param>
/// <param name="ClientId">The application (client) id.</param>
public sealed record AppRegistration(string TenantId, string ClientId);
