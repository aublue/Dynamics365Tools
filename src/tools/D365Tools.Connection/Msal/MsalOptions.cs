// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading.Tasks;
using Microsoft.Identity.Client;

namespace D365Tools.Connection.Msal;

/// <summary>Options of <see cref="MsalIdentityClientFactory"/>. The defaults fit the Azure public cloud.</summary>
public sealed record MsalOptions
{
    /// <summary>Gets the authority host; the tenant is appended. Default: <c>https://login.microsoftonline.com/</c>.</summary>
    public Uri AuthorityHost { get; init; } = new("https://login.microsoftonline.com/");

    /// <summary>Gets the redirect URI of interactive sign-ins. A loopback URI makes MSAL listen on a free local port.</summary>
    public Uri RedirectUri { get; init; } = new("http://localhost");

    /// <summary>
    /// Gets the function that opens the system browser at the sign-in URL. <see langword="null"/> uses the MSAL
    /// default (<c>xdg-open</c> on Linux). Set it to print the URL when no browser can be started.
    /// </summary>
    public Func<Uri, Task>? OpenBrowser { get; init; }

    /// <summary>Gets the HTTP client factory used by MSAL; <see langword="null"/> uses the MSAL default.</summary>
    public IMsalHttpClientFactory? HttpClientFactory { get; init; }
}
