// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Browser.Routing;

/// <summary>
/// The authenticated HTTP client of the browser: it sends the page's requests to the environment with the profile's
/// Windows credentials (managed NTLM, as the Web API connection of ADR 0053 does). For labs without DNS, a host address
/// replaces the host in the request URI while the <c>Host</c> header keeps the name, because the NTLM handshake looks up
/// the service name of the host it connects to.
/// </summary>
public sealed class EnvironmentClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly IPAddress? _hostAddress;

    /// <summary>Creates the client.</summary>
    /// <param name="http">Sends the requests; disposed with this client.</param>
    /// <param name="hostAddress">The address to connect to instead of resolving the host, or null.</param>
    internal EnvironmentClient(HttpClient http, IPAddress? hostAddress)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _hostAddress = hostAddress;
    }

    /// <summary>Creates the client for a profile with Windows authentication.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="secrets">Resolves the password reference.</param>
    /// <param name="hostAddress">The address to connect to instead of resolving the host, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The client.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.AuthenticationUnsupported"/> for other kinds; secret errors.</exception>
    public static async Task<EnvironmentClient> CreateAsync(
        ConnectionProfile profile,
        ISecretResolver secrets,
        IPAddress? hostAddress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(secrets);
        var settings = profile.Authentication;
        if (settings.Kind != AuthenticationKind.Windows || settings.Username is null || settings.SecretReference is null)
        {
            throw new D365Exception(BrowserErrorKeys.AuthenticationUnsupported, new TranslationArgument("kind", settings.Kind.ToString()));
        }

        var password = await secrets.ResolveAsync(settings.SecretReference, cancellationToken);
        AppContext.SetSwitch(WindowsServiceConnector.ManagedNtlmSwitch, true);
        return new EnvironmentClient(new HttpClient(Handler(settings.Username, password)) { Timeout = RequestTimeout }, hostAddress);
    }

    /// <summary>Gets the timeout of one request.</summary>
    internal static TimeSpan RequestTimeout { get; } = TimeSpan.FromMinutes(3);

    /// <summary>Gets the timeout of the client.</summary>
    internal TimeSpan Timeout => _http.Timeout;

    /// <summary>
    /// The handler: Windows credentials, no redirects (the page follows them itself) and no cookie container (cookies
    /// travel as headers between the page and the environment).
    /// </summary>
    /// <param name="username">The user as <c>DOMAIN\name</c> or <c>name@domain</c>.</param>
    /// <param name="password">The password.</param>
    /// <returns>The handler.</returns>
    internal static SocketsHttpHandler Handler(string username, string password) => new()
    {
        Credentials = WindowsServiceConnector.Credential(username, password),
        AllowAutoRedirect = false,
        UseCookies = false,
    };

    /// <summary>Sends a request to the environment.</summary>
    /// <param name="request">The request; its URI must be absolute.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The response.</returns>
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_hostAddress is not null)
        {
            var target = new UriBuilder(request.RequestUri!);
            request.Headers.Host = target.Uri.Authority;
            target.Host = _hostAddress.ToString();
            request.RequestUri = target.Uri;
        }

        return _http.SendAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose() => _http.Dispose();
}
