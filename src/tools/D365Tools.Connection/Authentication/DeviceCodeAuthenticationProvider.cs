// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>Shows a device code to the user (implemented by the CLI or another front end).</summary>
public interface IDeviceCodePresenter
{
    /// <summary>Tells the user where to enter which code.</summary>
    /// <param name="prompt">The code and verification URL.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the prompt is shown.</returns>
    Task PresentAsync(DeviceCodePrompt prompt, CancellationToken cancellationToken);
}

/// <summary>
/// Device code sign-in for machines without a browser (SSH sessions, containers). Needs <c>clientId</c>;
/// <c>tenantId</c> defaults to <c>organizations</c>, <c>username</c> picks the cached account.
/// </summary>
public sealed class DeviceCodeAuthenticationProvider : IAuthenticationProvider
{
    private readonly IIdentityClientFactory _clients;
    private readonly IDeviceCodePresenter _presenter;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    /// <param name="presenter">Shows the device code.</param>
    public DeviceCodeAuthenticationProvider(IIdentityClientFactory clients, IDeviceCodePresenter presenter)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.DeviceCode;

    /// <inheritdoc/>
    public async Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.User(settings);
        var client = await _clients.CreateUserClientAsync(app, cancellationToken).ConfigureAwait(false);
        return new UserTokenProvider(
            client,
            settings.Username,
            (user, scopes, token) => user.AcquireWithDeviceCodeAsync(scopes, _presenter.PresentAsync, token));
    }
}
