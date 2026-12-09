// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Connection.Tokens;

/// <summary>Acquires access tokens for one signed-in identity. Implementations cache and refresh tokens.</summary>
public interface ITokenProvider
{
    /// <summary>Gets a valid token for the scopes, signing in when necessary.</summary>
    /// <param name="scopes">The scopes, for example <c>https://contoso.crm.dynamics.com/.default</c>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">Sign-in failed (<see cref="ConnectionErrorKeys.AuthenticationFailed"/>).</exception>
    Task<AccessToken> GetTokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancellationToken);
}
