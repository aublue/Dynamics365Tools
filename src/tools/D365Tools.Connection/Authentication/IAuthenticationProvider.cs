// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// Turns the settings of one authentication kind into a token provider. A new sign-in method is a new
/// implementation registered with <see cref="TokenProviderFactory"/>; nothing else changes.
/// </summary>
public interface IAuthenticationProvider
{
    /// <summary>Gets the authentication kind this provider handles.</summary>
    AuthenticationKind Kind { get; }

    /// <summary>Validates the settings, resolves referenced secrets and creates the token provider.</summary>
    /// <param name="settings">The settings of a profile whose kind is <see cref="Kind"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token provider. No sign-in happens yet.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">A setting is missing or a secret cannot be resolved.</exception>
    Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken);
}

/// <summary>Creates the token provider for a profile.</summary>
public interface ITokenProviderFactory
{
    /// <summary>Creates the token provider for the profile's authentication kind.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token provider.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The kind is not supported or the settings are invalid.</exception>
    Task<ITokenProvider> CreateAsync(ConnectionProfile profile, CancellationToken cancellationToken);
}
