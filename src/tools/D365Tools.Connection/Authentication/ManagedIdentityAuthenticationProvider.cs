// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// Sign-in with the managed identity of the hosting Azure resource. <c>clientId</c> selects a user-assigned
/// identity; without it the system-assigned identity is used.
/// </summary>
public sealed class ManagedIdentityAuthenticationProvider : IAuthenticationProvider
{
    private readonly IIdentityClientFactory _clients;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    public ManagedIdentityAuthenticationProvider(IIdentityClientFactory clients)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.ManagedIdentity;

    /// <inheritdoc/>
    public Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var clientId = string.IsNullOrWhiteSpace(settings.ClientId) ? null : settings.ClientId;
        return Task.FromResult(_clients.CreateForManagedIdentity(clientId));
    }
}
