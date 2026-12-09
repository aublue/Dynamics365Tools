// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Logging;
using D365Tools.Connection.TokenCache;
using D365Tools.Connection.Tokens;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.AppConfig;

namespace D365Tools.Connection.Msal;

/// <summary>
/// Builds MSAL clients. App-only clients keep their tokens in memory; public clients get the persistent user token
/// cache. MSAL diagnostics go to the logger at warning level and above, without PII and with secrets redacted.
/// </summary>
public sealed class MsalIdentityClientFactory : IIdentityClientFactory
{
    private static readonly Action<ILogger, string, Exception?> _logMsalMessage = LoggerMessage.Define<string>(
        Microsoft.Extensions.Logging.LogLevel.Debug,
        new EventId(2, "Msal"),
        "MSAL: {Message}");

    private readonly MsalOptions _options;
    private readonly ITokenCachePersistence _cache;
    private readonly ILogger _logger;

    /// <summary>Creates the factory.</summary>
    /// <param name="options">Authority host, redirect URI, browser launcher and HTTP client factory.</param>
    /// <param name="cache">Persists the user token cache.</param>
    /// <param name="logger">Receives MSAL diagnostics.</param>
    public MsalIdentityClientFactory(MsalOptions options, ITokenCachePersistence cache, ILogger logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public ITokenProvider CreateWithSecret(AppRegistration app, string secret) =>
        new ConfidentialClientTokenProvider(Confidential(app).WithClientSecret(secret).Build());

    /// <inheritdoc/>
    public ITokenProvider CreateWithCertificate(AppRegistration app, X509Certificate2 certificate) =>
        new ConfidentialClientTokenProvider(Confidential(app).WithCertificate(certificate).Build());

    /// <inheritdoc/>
    public ITokenProvider CreateWithAssertion(AppRegistration app, Func<CancellationToken, Task<string>> assertion)
    {
        ArgumentNullException.ThrowIfNull(assertion);
        var builder = Confidential(app).WithClientAssertion(request => assertion(request.CancellationToken));
        return new ConfidentialClientTokenProvider(builder.Build());
    }

    /// <inheritdoc/>
    public ITokenProvider CreateForManagedIdentity(string? userAssignedClientId)
    {
        var identity = userAssignedClientId is null
            ? ManagedIdentityId.SystemAssigned
            : ManagedIdentityId.WithUserAssignedClientId(userAssignedClientId);
        return new ManagedIdentityTokenProvider(Configure(ManagedIdentityApplicationBuilder.Create(identity)).Build());
    }

    /// <inheritdoc/>
    public async Task<IUserClient> CreateUserClientAsync(AppRegistration app, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(app);
        var application = Configure(PublicClientApplicationBuilder.Create(app.ClientId))
            .WithAuthority(Authority(app))
            .WithRedirectUri(_options.RedirectUri.OriginalString)
            .Build();
        await _cache.AttachAsync(application.UserTokenCache).ConfigureAwait(false);
        return new MsalUserClient(application, _options.OpenBrowser);
    }

    private ConfidentialClientApplicationBuilder Confidential(AppRegistration app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return Configure(ConfidentialClientApplicationBuilder.Create(app.ClientId)).WithAuthority(Authority(app));
    }

    private string Authority(AppRegistration app) => new Uri(_options.AuthorityHost, app.TenantId).AbsoluteUri;

    private T Configure<T>(T builder)
        where T : BaseAbstractApplicationBuilder<T> =>
        builder
            .WithHttpClientFactory(_options.HttpClientFactory)
            .WithLogging(
                (_, message, _) => _logMsalMessage(_logger, SecretRedactor.Redact(message), null),
                Microsoft.Identity.Client.LogLevel.Warning,
                enablePiiLogging: false,
                enableDefaultPlatformLogging: false);
}
