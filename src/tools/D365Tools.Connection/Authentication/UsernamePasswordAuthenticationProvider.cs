// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tokens;
using Microsoft.Extensions.Logging;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// Username/password sign-in (resource owner password credentials, ROPC). <b>Discouraged</b> by Microsoft: it does
/// not work for accounts with MFA, federated accounts or conditional access, and the provider logs a warning each
/// time it is used. Needs <c>clientId</c>, <c>username</c> and <c>secretReference</c> (the password source);
/// <c>tenantId</c> defaults to <c>organizations</c>.
/// </summary>
public sealed class UsernamePasswordAuthenticationProvider : IAuthenticationProvider
{
    private static readonly Action<ILogger, Exception?> _logDiscouraged = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(3, "UsernamePasswordDiscouraged"),
        "Username/password sign-in (ROPC) is discouraged and fails for accounts with MFA; prefer interactive browser or device code sign-in.");

    private readonly IIdentityClientFactory _clients;
    private readonly ISecretResolver _secrets;
    private readonly ILogger _logger;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    /// <param name="secrets">Resolves the password reference.</param>
    /// <param name="logger">Receives the discouragement warning.</param>
    public UsernamePasswordAuthenticationProvider(IIdentityClientFactory clients, ISecretResolver secrets, ILogger logger)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.UsernamePassword;

    /// <inheritdoc/>
    public async Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.User(settings);
        var username = RequiredSettings.Require(settings.Username, Kind, nameof(settings.Username));
        var reference = RequiredSettings.Require(settings.SecretReference, Kind, nameof(settings.SecretReference));
        var password = await _secrets.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
        _logDiscouraged(_logger, null);
        var client = await _clients.CreateUserClientAsync(app, cancellationToken).ConfigureAwait(false);
        return new UserTokenProvider(
            client,
            username,
            (user, scopes, token) => user.AcquireWithPasswordAsync(scopes, username, password, token));
    }
}
