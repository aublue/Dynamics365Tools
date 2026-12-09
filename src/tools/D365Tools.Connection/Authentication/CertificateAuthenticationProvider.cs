// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;

namespace D365Tools.Connection.Authentication;

/// <summary>
/// App-only sign-in with a certificate. Needs <c>tenantId</c>, <c>clientId</c> and either <c>certificatePath</c>
/// (PKCS#12 file, password through <c>secretReference</c>) or <c>certificateThumbprint</c> (current user's store).
/// </summary>
public sealed class CertificateAuthenticationProvider : IAuthenticationProvider
{
    private readonly IIdentityClientFactory _clients;
    private readonly ICertificateLoader _certificates;

    /// <summary>Creates the provider.</summary>
    /// <param name="clients">Builds the identity client.</param>
    /// <param name="certificates">Loads the certificate.</param>
    public CertificateAuthenticationProvider(IIdentityClientFactory clients, ICertificateLoader certificates)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _certificates = certificates ?? throw new ArgumentNullException(nameof(certificates));
    }

    /// <inheritdoc/>
    public AuthenticationKind Kind => AuthenticationKind.Certificate;

    /// <inheritdoc/>
    public async Task<ITokenProvider> CreateAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var app = RequiredSettings.AppOnly(settings);
        var certificate = await _certificates.LoadAsync(settings, cancellationToken).ConfigureAwait(false);
        return _clients.CreateWithCertificate(app, certificate);
    }
}
