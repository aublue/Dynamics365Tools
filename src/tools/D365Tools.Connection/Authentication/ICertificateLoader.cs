// SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;

namespace D365Tools.Connection.Authentication;

/// <summary>Loads the client certificate of a profile.</summary>
public interface ICertificateLoader
{
    /// <summary>Loads the certificate from <see cref="AuthenticationSettings.CertificatePath"/> or, when no path is set, from the store by <see cref="AuthenticationSettings.CertificateThumbprint"/>.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The certificate with its private key.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The certificate is missing, unreadable or has no private key.</exception>
    Task<X509Certificate2> LoadAsync(AuthenticationSettings settings, CancellationToken cancellationToken);
}
