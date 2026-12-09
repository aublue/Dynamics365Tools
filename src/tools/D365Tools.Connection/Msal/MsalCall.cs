// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading.Tasks;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Identity.Client;

namespace D365Tools.Connection.Msal;

/// <summary>Runs an MSAL request and maps its result and errors to our types.</summary>
internal static class MsalCall
{
    /// <summary>Runs <paramref name="request"/>; an <see cref="MsalException"/> becomes <see cref="ConnectionErrorKeys.AuthenticationFailed"/>.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The token.</returns>
    public static async Task<AccessToken> RunAsync(Func<Task<AuthenticationResult>> request)
    {
        try
        {
            var result = await request().ConfigureAwait(false);
            return ToToken(result);
        }
        catch (MsalException exception)
        {
            throw Failed(exception);
        }
    }

    /// <summary>Maps an MSAL result.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The token.</returns>
    public static AccessToken ToToken(AuthenticationResult result) => new(result.AccessToken, result.ExpiresOn);

    /// <summary>Maps an MSAL error. Only the MSAL error code goes into the message; details stay in the inner exception.</summary>
    /// <param name="exception">The MSAL error.</param>
    /// <returns>The mapped exception.</returns>
    public static D365Exception Failed(MsalException exception) =>
        new(
            new D365Error(ConnectionErrorKeys.AuthenticationFailed, new TranslationArgument("reason", exception.ErrorCode)),
            exception);
}
