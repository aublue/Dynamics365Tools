// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Msal;

/// <summary>User sign-in flows of a public client. Every method returns a token or throws a mapped error.</summary>
public interface IUserClient
{
    /// <summary>Returns a token from the cache (refreshing it silently) or <see langword="null"/> when the user must sign in.</summary>
    /// <param name="scopes">The scopes.</param>
    /// <param name="username">Selects the cached account; <see langword="null"/> takes the first one.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    Task<AccessToken?> TryAcquireSilentAsync(IReadOnlyCollection<string> scopes, string? username, CancellationToken cancellationToken);

    /// <summary>Signs in in the system browser with a loopback redirect.</summary>
    /// <param name="scopes">The scopes.</param>
    /// <param name="loginHint">Pre-fills the account, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token.</returns>
    Task<AccessToken> AcquireInteractiveAsync(IReadOnlyCollection<string> scopes, string? loginHint, CancellationToken cancellationToken);

    /// <summary>Signs in with a device code that the user enters on another device.</summary>
    /// <param name="scopes">The scopes.</param>
    /// <param name="present">Shows the code to the user.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token.</returns>
    Task<AccessToken> AcquireWithDeviceCodeAsync(
        IReadOnlyCollection<string> scopes,
        Func<DeviceCodePrompt, CancellationToken, Task> present,
        CancellationToken cancellationToken);

    /// <summary>Signs in with username and password (ROPC). Discouraged; fails for accounts with MFA.</summary>
    /// <param name="scopes">The scopes.</param>
    /// <param name="username">The username.</param>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token.</returns>
    Task<AccessToken> AcquireWithPasswordAsync(
        IReadOnlyCollection<string> scopes,
        string username,
        string password,
        CancellationToken cancellationToken);
}

/// <summary>What the user needs to complete a device code sign-in.</summary>
/// <param name="UserCode">The code to enter.</param>
/// <param name="VerificationUrl">Where to enter it.</param>
/// <param name="ExpiresOn">When the code expires.</param>
public sealed record DeviceCodePrompt(string UserCode, Uri VerificationUrl, DateTimeOffset ExpiresOn);
