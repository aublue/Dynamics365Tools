// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// App-only sign-in with a client secret. Needs <c>tenantId</c>, <c>clientId</c> and <c>secretReference</c>;
/// the secret itself comes from the referenced source (environment variable or keyring), never from the profile.
/// </summary>
public sealed class ClientSecretAuthenticationProvider : IAuthenticationProvider
{
    private readonly IIdentityClientFactory _clients;
    private readonly ISecretResolver _secrets;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    /// <param name="secrets">Resolves the secret reference.</param>
    public ClientSecretAuthenticationProvider(IIdentityClientFactory clients, ISecretResolver secrets)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.ClientSecret;

    /// <inheritdoc/>
    public async Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.AppOnly(settings);
        var reference = RequiredSettings.Require(settings.SecretReference, Kind, nameof(settings.SecretReference));
        var secret = await _secrets.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
        return _clients.CreateWithSecret(app, secret);
    }
}
