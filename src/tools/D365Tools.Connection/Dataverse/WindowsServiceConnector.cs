// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.WebApi;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Connection.Dataverse;

/// <summary>
/// Opens the session of an authentication kind that does not sign in with tokens. The connection factory asks a
/// connector first and falls back to the token flow for kinds no connector handles.
/// </summary>
public interface IServiceConnector
{
    /// <summary>Gets the authentication kind this connector handles.</summary>
    AuthenticationKind Kind { get; }

    /// <summary>Validates the settings, resolves referenced secrets and creates the service.</summary>
    /// <param name="profile">A profile whose kind is <see cref="Kind"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The service. It authenticates on its first call.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">A setting is missing or a secret cannot be resolved.</exception>
    Task<IOrganizationServiceAsync2> ConnectAsync(ConnectionProfile profile, CancellationToken cancellationToken);
}

/// <summary>
/// Windows authentication against Dynamics 365 on-premises: NTLM or Negotiate with a domain account, through the Web
/// API (the SDK service client supports only OAuth on .NET). Needs <c>username</c> (<c>DOMAIN\user</c> or
/// <c>user@domain</c>) and <c>secretReference</c> (the password source). .NET's managed NTLM implementation is
/// switched on, so no system GSSAPI/NTLM plug-in is needed on Linux.
/// </summary>
public sealed class WindowsServiceConnector : IServiceConnector
{
    /// <summary>The Web API version of Dynamics 365 9.1 on-premises.</summary>
    public const string ApiPath = "api/data/v9.1/";

    /// <summary>The runtime switch that selects the managed NTLM implementation on Linux.</summary>
    public const string ManagedNtlmSwitch = "System.Net.Security.UseManagedNtlm";

    private readonly ISecretResolver _secrets;
    private readonly Func<HttpMessageHandler, HttpMessageHandler> _wrap;

    /// <summary>Creates the connector.</summary>
    /// <param name="secrets">Resolves the password reference.</param>
    public WindowsServiceConnector(ISecretResolver secrets)
        : this(secrets, handler => handler)
    {
    }

    /// <summary>Creates the connector with a seam for the HTTP handler.</summary>
    /// <param name="secrets">Resolves the password reference.</param>
    /// <param name="wrap">Wraps or replaces the authenticating handler (tests).</param>
    internal WindowsServiceConnector(ISecretResolver secrets, Func<HttpMessageHandler, HttpMessageHandler> wrap)
    {
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _wrap = wrap;
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.Windows;

    /// <inheritdoc/>
    public async Task<IOrganizationServiceAsync2> ConnectAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var settings = profile.Authentication;
        var username = RequiredSettings.Require(settings.Username, Kind, nameof(settings.Username));
        var reference = RequiredSettings.Require(settings.SecretReference, Kind, nameof(settings.SecretReference));
        var password = await _secrets.ResolveAsync(reference, cancellationToken);
        AppContext.SetSwitch(ManagedNtlmSwitch, true);
        var handler = new SocketsHttpHandler
        {
            Credentials = Credential(username, password),
            PreAuthenticate = true,
            AllowAutoRedirect = false,
        };
        var client = new HttpClient(_wrap(handler)) { Timeout = TimeSpan.FromMinutes(10) };
        return new OrganizationWebApiClient(new WebApiTransport(client, ApiRoot(profile.EnvironmentUrl)));
    }

    /// <summary>The API root of an organization URL such as <c>http://server/org</c>.</summary>
    /// <param name="environmentUrl">The organization URL.</param>
    /// <returns>The API root, for example <c>http://server/org/api/data/v9.1/</c>.</returns>
    internal static Uri ApiRoot(Uri environmentUrl)
    {
        var builder = new UriBuilder(environmentUrl) { Query = string.Empty, Fragment = string.Empty };
        builder.Path = builder.Path.TrimEnd('/') + "/" + ApiPath;
        return builder.Uri;
    }

    /// <summary>The network credential of <c>DOMAIN\user</c> or <c>user@domain</c>.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="password">The password.</param>
    /// <returns>The credential.</returns>
    internal static NetworkCredential Credential(string username, string password)
    {
        var separator = username.IndexOf('\\', StringComparison.Ordinal);
        return separator < 0
            ? new NetworkCredential(username, password)
            : new NetworkCredential(username[(separator + 1)..], password, username[..separator]);
    }
}
