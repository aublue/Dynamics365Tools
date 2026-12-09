// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// App-only sign-in with a federated credential (workload identity federation). Needs <c>tenantId</c>,
/// <c>clientId</c> and the token file path from <c>tokenFilePath</c> or the <c>AZURE_FEDERATED_TOKEN_FILE</c>
/// variable. The file (for example a GitHub Actions OIDC token written by a workflow step) is read again for every
/// token request, so rotated tokens are picked up.
/// </summary>
public sealed class FederatedCredentialAuthenticationProvider : IAuthenticationProvider
{
    /// <summary>The variable that workload identity environments use for the token file.</summary>
    public const string TokenFileVariable = "AZURE_FEDERATED_TOKEN_FILE";

    private readonly IIdentityClientFactory _clients;
    private readonly IEnvironmentVariables _environment;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    /// <param name="environment">Supplies the token file variable.</param>
    public FederatedCredentialAuthenticationProvider(IIdentityClientFactory clients, IEnvironmentVariables environment)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.FederatedCredential;

    /// <inheritdoc/>
    public Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.AppOnly(settings);
        var path = settings.TokenFilePath
            ?? _environment.Read(TokenFileVariable)
            ?? throw RequiredSettings.Missing(Kind, nameof(settings.TokenFilePath));
        return Task.FromResult(_clients.CreateWithAssertion(app, token => ReadAssertionAsync(path, token)));
    }

    /// <summary>Reads the current assertion from the token file.</summary>
    /// <param name="path">The token file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The trimmed assertion.</returns>
    /// <exception cref="D365Exception">The file is missing, unreadable or empty.</exception>
    internal static async Task<string> ReadAssertionAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var assertion = (await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).Trim();
            return assertion.Length > 0 ? assertion : throw new IOException();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new D365Exception(
                new D365Error(ConnectionErrorKeys.FederatedTokenUnreadable, new TranslationArgument("path", path)),
                exception);
        }
    }
}
