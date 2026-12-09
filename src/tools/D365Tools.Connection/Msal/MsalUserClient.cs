// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Tokens;
using Microsoft.Identity.Client;

namespace D365Tools.Connection.Msal;

/// <summary>User flows on an MSAL public client whose user token cache is already persisted.</summary>
internal sealed class MsalUserClient(IPublicClientApplication application, Func<Uri, Task>? openBrowser) : IUserClient
{
    /// <summary>Gets the wrapped MSAL application.</summary>
    public IPublicClientApplication Application { get; } = application;

    /// <inheritdoc/>
    public async Task<AccessToken?> TryAcquireSilentAsync(
        IReadOnlyCollection<string> scopes,
        string? username,
        CancellationToken cancellationToken)
    {
        var accounts = await Application.GetAccountsAsync().ConfigureAwait(false);
        var account = accounts.FirstOrDefault(candidate => username is null || IsUser(candidate, username));
        if (account is null)
        {
            return null;
        }

        try
        {
            var result = await Application.AcquireTokenSilent(scopes, account).ExecuteAsync(cancellationToken)
                .ConfigureAwait(false);
            return MsalCall.ToToken(result);
        }
        catch (MsalUiRequiredException)
        {
            return null;
        }
        catch (MsalException exception)
        {
            throw MsalCall.Failed(exception);
        }
    }

    /// <inheritdoc/>
    public Task<AccessToken> AcquireInteractiveAsync(
        IReadOnlyCollection<string> scopes,
        string? loginHint,
        CancellationToken cancellationToken) =>
        MsalCall.RunAsync(() => Application.AcquireTokenInteractive(scopes)
            .WithLoginHint(loginHint)
            .WithUseEmbeddedWebView(false)
            .WithSystemWebViewOptions(new SystemWebViewOptions { OpenBrowserAsync = openBrowser })
            .ExecuteAsync(cancellationToken));

    /// <inheritdoc/>
    public Task<AccessToken> AcquireWithDeviceCodeAsync(
        IReadOnlyCollection<string> scopes,
        Func<DeviceCodePrompt, CancellationToken, Task> present,
        CancellationToken cancellationToken) =>
        MsalCall.RunAsync(() => Application
            .AcquireTokenWithDeviceCode(scopes, code => present(ToPrompt(code), cancellationToken))
            .ExecuteAsync(cancellationToken));

#pragma warning disable CS0618 // ROPC is deprecated by MSAL; it stays supported as an explicitly discouraged option for accounts without MFA (see README).
    /// <inheritdoc/>
    public Task<AccessToken> AcquireWithPasswordAsync(
        IReadOnlyCollection<string> scopes,
        string username,
        string password,
        CancellationToken cancellationToken) =>
        MsalCall.RunAsync(() => Application
            .AcquireTokenByUsernamePassword(scopes, username, password)
            .ExecuteAsync(cancellationToken));
#pragma warning restore CS0618

    private static bool IsUser(IAccount account, string username) =>
        string.Equals(account.Username, username, StringComparison.OrdinalIgnoreCase);

    private static DeviceCodePrompt ToPrompt(DeviceCodeResult code) =>
        new(code.UserCode, new Uri(code.VerificationUrl), code.ExpiresOn);
}
