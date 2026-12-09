// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// Interactive sign-in in the system browser with a loopback redirect (<c>http://localhost</c>); works with MFA.
/// Needs <c>clientId</c> (a public client app registration with that redirect URI); <c>tenantId</c> defaults to
/// <c>organizations</c>, <c>username</c> is used as login hint and to pick the cached account.
/// </summary>
public sealed class InteractiveBrowserAuthenticationProvider : IAuthenticationProvider
{
    private readonly IIdentityClientFactory _clients;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    public InteractiveBrowserAuthenticationProvider(IIdentityClientFactory clients)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.InteractiveBrowser;

    /// <inheritdoc/>
    public async Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.User(settings);
        var client = await _clients.CreateUserClientAsync(app, cancellationToken).ConfigureAwait(false);
        var loginHint = settings.Username;
        return new UserTokenProvider(
            client,
            loginHint,
            (user, scopes, token) => user.AcquireInteractiveAsync(scopes, loginHint, token));
    }
}
