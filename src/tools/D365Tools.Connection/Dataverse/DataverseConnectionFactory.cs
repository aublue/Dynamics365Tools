// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Connection.Dataverse;

/// <summary>Opens Dataverse sessions for tools; the only place that combines profiles, guards and sign-in.</summary>
public interface IDataverseConnectionFactory
{
    /// <summary>Checks the environment guard, creates the token provider and opens the session.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="request">The requested capabilities.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The connection.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The guard refuses the request, sign-in fails, or the client cannot connect.</exception>
    Task<DataverseConnection> ConnectAsync(ConnectionProfile profile, ConnectionRequest request, CancellationToken cancellationToken);
}

/// <summary>Builds the service client from an environment URL and a token callback.</summary>
public interface IServiceClientBuilder
{
    /// <summary>Creates a connected client.</summary>
    /// <param name="environmentUrl">The environment URL.</param>
    /// <param name="tokenCallback">Returns a current access token; called by the client before requests.</param>
    /// <returns>The connected client.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The client cannot connect (<see cref="ConnectionErrorKeys.DataverseConnectFailed"/>).</exception>
    IOrganizationServiceAsync2 Build(Uri environmentUrl, Func<string, Task<string>> tokenCallback);
}

/// <summary>
/// Default <see cref="IDataverseConnectionFactory"/>: a registered <see cref="IServiceConnector"/> opens the session of
/// its authentication kind (Windows authentication on-premises); every other kind gets the service client with a token
/// callback, never a connection string or secret.
/// </summary>
public sealed class DataverseConnectionFactory : IDataverseConnectionFactory
{
    private readonly ITokenProviderFactory _tokenProviders;
    private readonly IServiceClientBuilder _clients;
    private readonly Dictionary<AuthenticationKind, IServiceConnector> _connectors;

    /// <summary>Creates the factory for token-based kinds only.</summary>
    /// <param name="tokenProviders">Creates the token provider of a profile.</param>
    /// <param name="clients">Builds the service client.</param>
    public DataverseConnectionFactory(ITokenProviderFactory tokenProviders, IServiceClientBuilder clients)
        : this(tokenProviders, clients, [])
    {
    }

    /// <summary>Creates the factory.</summary>
    /// <param name="tokenProviders">Creates the token provider of a profile.</param>
    /// <param name="clients">Builds the service client.</param>
    /// <param name="connectors">Open the sessions of kinds without tokens; at most one per kind.</param>
    public DataverseConnectionFactory(ITokenProviderFactory tokenProviders, IServiceClientBuilder clients, IEnumerable<IServiceConnector> connectors)
    {
        _tokenProviders = tokenProviders ?? throw new ArgumentNullException(nameof(tokenProviders));
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _connectors = (connectors ?? throw new ArgumentNullException(nameof(connectors))).ToDictionary(connector => connector.Kind);
    }

    /// <inheritdoc/>
    public async Task<DataverseConnection> ConnectAsync(
        ConnectionProfile profile,
        ConnectionRequest request,
        CancellationToken cancellationToken)
    {
        var capabilities = ConnectionCapabilities.Resolve(profile, request);
        if (_connectors.TryGetValue(profile.Authentication.Kind, out var connector))
        {
            return new DataverseConnection(profile.Name, capabilities, await connector.ConnectAsync(profile, cancellationToken));
        }

        var tokens = await _tokenProviders.CreateAsync(profile, cancellationToken);
        string[] scopes = [DataverseScope.For(profile.EnvironmentUrl)];
        var service = _clients.Build(
            profile.EnvironmentUrl,
            async _ => (await tokens.GetTokenAsync(scopes, CancellationToken.None)).Value);
        return new DataverseConnection(profile.Name, capabilities, service);
    }
}
