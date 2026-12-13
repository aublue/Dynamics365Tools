// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Browser.Hosting;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Logging;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.TokenCache;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using Microsoft.Extensions.Logging;

namespace D365Tools.Mcp.Hosting;

/// <summary>
/// Composes the production services of the stdio server: the profile file, sign-in providers with the keyring
/// token cache, and the Dataverse connection factory. Nothing here signs in or touches the keyring until a
/// connection is opened.
/// </summary>
public static class DefaultServices
{
    /// <summary>Creates the host.</summary>
    /// <param name="environment">The environment variables.</param>
    /// <param name="error">Standard error: logs, audit entries and the device code prompt.</param>
    /// <param name="loggers">Creates the loggers.</param>
    /// <returns>The host.</returns>
    public static McpHost CreateHost(IEnvironmentVariables environment, TextWriter error, ILoggerFactory loggers)
    {
        // ConfigurationPaths rejects a null environment.
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(loggers);
        var logger = new RedactingLogger(loggers.CreateLogger("connection"));
        var paths = new ConfigurationPaths(environment);
        var secrets = new SecretResolver([new EnvironmentSecretSource(environment), new KeyringSecretSource(new ProcessRunner())]);
        var cache = new KeyringTokenCachePersistence(
            TokenCacheOptions.FromEnvironment(paths, environment), new MsalCacheStorageFactory(), logger);
        var clients = new MsalIdentityClientFactory(new MsalOptions(), cache, logger);
        var tokens = new TokenProviderFactory(AuthenticationProviders.CreateAll(
            clients, secrets, new CertificateLoader(secrets), environment, new TextWriterDeviceCodePresenter(error), logger));
        var connections = new DataverseConnectionFactory(tokens, new ServiceClientBuilder(logger), [new WindowsServiceConnector(secrets)]);
        return new McpHost(
            new JsonFileConnectionProfileStore(paths.ProfileFile()),
            connections,
            loggers,
            new JsonLineAuditSink(error),
            error,
            paths.CacheDirectory(),
            (profile, settings) => SharedBrowser.Create(profile, secrets, settings.BrowserHostAddress, Limits(settings), environment));
    }

    /// <summary>The lifecycle limits of the screenshot browser from the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The limits.</returns>
    internal static BrowserLimits Limits(McpSettings settings) =>
        new(TimeSpan.FromSeconds(settings.BrowserIdleTimeout), settings.BrowserMemoryLimit * 1024L * 1024L);
}
