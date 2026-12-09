// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// Token provider for user flows: the cached token (refreshed silently) first, the provider's sign-in only when
/// the user must sign in. Calls are serialized so concurrent requests cannot start two sign-ins at once.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "SemaphoreSlim needs disposal only when its AvailableWaitHandle is used, which this class never does.")]
internal sealed class UserTokenProvider : ITokenProvider
{
    private readonly IUserClient _client;
    private readonly string? _username;
    private readonly Func<IUserClient, IReadOnlyCollection<string>, CancellationToken, Task<AccessToken>> _signIn;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the provider.</summary>
    /// <param name="client">The public client.</param>
    /// <param name="username">Selects the cached account; <see langword="null"/> takes the first one.</param>
    /// <param name="signIn">The sign-in used when no cached token can be used.</param>
    public UserTokenProvider(
        IUserClient client,
        string? username,
        Func<IUserClient, IReadOnlyCollection<string>, CancellationToken, Task<AccessToken>> signIn)
    {
        _client = client;
        _username = username;
        _signIn = signIn;
    }

    /// <inheritdoc/>
    public async Task<AccessToken> GetTokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var cached = await _client.TryAcquireSilentAsync(scopes, _username, cancellationToken).ConfigureAwait(false);
            return cached ?? await _signIn(_client, scopes, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
