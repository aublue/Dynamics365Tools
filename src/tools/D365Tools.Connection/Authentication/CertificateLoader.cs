// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Authentication;

/// <summary>Loads certificates from PKCS#12 files or from an X.509 store (default: current user, <c>My</c>).</summary>
public sealed class CertificateLoader : ICertificateLoader
{
    private readonly ISecretResolver _secrets;
    private readonly Func<X509Store> _openStore;

    /// <summary>Creates the loader for the current user's personal store.</summary>
    /// <param name="secrets">Resolves the file password reference.</param>
    public CertificateLoader(ISecretResolver secrets)
        : this(secrets, () => new X509Store(StoreName.My, StoreLocation.CurrentUser))
    {
    }

    /// <summary>Creates the loader.</summary>
    /// <param name="secrets">Resolves the file password reference.</param>
    /// <param name="openStore">Creates the (not yet opened) store to search by thumbprint.</param>
    public CertificateLoader(ISecretResolver secrets, Func<X509Store> openStore)
    {
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _openStore = openStore ?? throw new ArgumentNullException(nameof(openStore));
    }

    /// <inheritdoc/>
    public async Task<X509Certificate2> LoadAsync(AuthenticationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var certificate = settings.CertificatePath is { Length: > 0 } path
            ? await LoadFileAsync(path, settings.SecretReference, cancellationToken).ConfigureAwait(false)
            : FindInStore(RequiredSettings.Require(
                settings.CertificateThumbprint,
                settings.Kind,
                nameof(settings.CertificateThumbprint)));
        if (!certificate.HasPrivateKey)
        {
            var thumbprint = certificate.Thumbprint;
            certificate.Dispose();
            throw new D365Exception(ConnectionErrorKeys.CertificateWithoutPrivateKey, new TranslationArgument("thumbprint", thumbprint));
        }

        return certificate;
    }

    private async Task<X509Certificate2> LoadFileAsync(string path, string? passwordReference, CancellationToken cancellationToken)
    {
        var password = passwordReference is null
            ? null
            : await _secrets.ResolveAsync(passwordReference, cancellationToken).ConfigureAwait(false);
        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new D365Exception(
                new D365Error(ConnectionErrorKeys.CertificateUnreadable, new TranslationArgument("path", path)),
                exception);
        }
    }

    private X509Certificate2 FindInStore(string thumbprint)
    {
        using var store = _openStore();
        store.Open(OpenFlags.ReadOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
        return found.Count > 0
            ? found[0]
            : throw new D365Exception(ConnectionErrorKeys.CertificateNotFound, new TranslationArgument("thumbprint", thumbprint));
    }
}
