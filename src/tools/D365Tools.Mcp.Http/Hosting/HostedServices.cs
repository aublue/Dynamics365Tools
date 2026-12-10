// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Logging;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.TokenCache;
using D365Tools.Mcp.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;

namespace D365Tools.Mcp.Http.Hosting;

/// <summary>
/// Composes the outbound Dataverse services of the hosted server: only app-only sign-ins (managed identity, client
/// secret, federated credential), secrets only from environment variables (for example a Container Apps secret that
/// references Key Vault), and no persistent token cache. Outbound sign-in uses the public Entra authority.
/// </summary>
internal static class HostedServices
{
    /// <summary>Creates the connection factory.</summary>
    /// <param name="environment">The environment variables.</param>
    /// <param name="logger">Receives redacted diagnostics.</param>
    /// <returns>The factory.</returns>
    public static IDataverseConnectionFactory Connections(IEnvironmentVariables environment, ILogger logger)
    {
        var redacting = new RedactingLogger(logger);
        var secrets = new SecretResolver([new EnvironmentSecretSource(environment)]);
        var clients = new MsalIdentityClientFactory(new MsalOptions(), NoUserTokenCache.Instance, redacting);
        var tokens = new TokenProviderFactory(
        [
            new ManagedIdentityAuthenticationProvider(clients),
            new ClientSecretAuthenticationProvider(clients, secrets),
            new FederatedCredentialAuthenticationProvider(clients, environment),
        ]);
        return new DataverseConnectionFactory(tokens, new ServiceClientBuilder(redacting));
    }

    /// <summary>Supplies <c>DVT_MCP_PROFILE=hosted</c> when unset: the hosted profile is built from the environment.</summary>
    internal sealed class HostedEnvironment(IEnvironmentVariables inner) : IEnvironmentVariables
    {
        /// <summary>The default profile name of the hosted server.</summary>
        public const string DefaultProfile = "hosted";

        private static readonly string ProfileVariable = SettingsParser.VariableOf("profile");

        public string? Read(string name) =>
            inner.Read(name) ?? (string.Equals(name, ProfileVariable, StringComparison.Ordinal) ? DefaultProfile : null);
    }

    /// <summary>App-only clients keep tokens in memory; user sign-ins, which need this cache, are not offered.</summary>
    internal sealed class NoUserTokenCache : ITokenCachePersistence
    {
        private NoUserTokenCache()
        {
        }

        public static NoUserTokenCache Instance { get; } = new();

        public Task AttachAsync(ITokenCache cache) => throw new NotSupportedException();
    }
}
