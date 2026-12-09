// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Tokens;
using Microsoft.Identity.Client;

namespace D365Tools.Connection.Msal;

/// <summary>Client credentials flow of a confidential client; MSAL caches the app token in memory.</summary>
internal sealed class ConfidentialClientTokenProvider(IConfidentialClientApplication application) : ITokenProvider
{
    /// <summary>Gets the wrapped MSAL application.</summary>
    public IConfidentialClientApplication Application { get; } = application;

    /// <inheritdoc/>
    public Task<AccessToken> GetTokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancellationToken) =>
        MsalCall.RunAsync(() => Application.AcquireTokenForClient(scopes).ExecuteAsync(cancellationToken));
}

/// <summary>Managed identity; MSAL expects a resource, so the <c>/.default</c> suffix of the first scope is removed.</summary>
internal sealed class ManagedIdentityTokenProvider(IManagedIdentityApplication application) : ITokenProvider
{
    private const string DefaultSuffix = "/.default";

    /// <summary>Gets the wrapped MSAL application.</summary>
    public IManagedIdentityApplication Application { get; } = application;

    /// <inheritdoc/>
    public Task<AccessToken> GetTokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancellationToken)
    {
        var resource = ResourceOf(scopes);
        return MsalCall.RunAsync(() => Application.AcquireTokenForManagedIdentity(resource).ExecuteAsync(cancellationToken));
    }

    /// <summary>Converts a scope such as <c>https://contoso.crm.dynamics.com/.default</c> to its resource.</summary>
    /// <param name="scopes">The scopes; only the first one is used.</param>
    /// <returns>The resource.</returns>
    internal static string ResourceOf(IReadOnlyCollection<string> scopes)
    {
        var scope = scopes.First();
        return scope.EndsWith(DefaultSuffix, StringComparison.Ordinal) ? scope[..^DefaultSuffix.Length] : scope;
    }
}
