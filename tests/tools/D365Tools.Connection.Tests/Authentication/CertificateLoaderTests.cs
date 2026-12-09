// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tests.Msal;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Authentication;

[TestClass]
public sealed class CertificateLoaderTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("d365tools-cert-").FullName;
    private readonly string _storeName = "d365tools-test-" + Guid.NewGuid().ToString("N");
    private readonly ISecretResolver _secrets = Substitute.For<ISecretResolver>();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
        using var store = OpenStore();
        store.Open(OpenFlags.ReadWrite);
        store.RemoveRange(store.Certificates);
    }

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CertificateLoader(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CertificateLoader(_secrets, null!));
    }

    [TestMethod]
    public async Task Load_NullSettings_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Loader().LoadAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Load_PasswordProtectedFile_UsesResolvedPassword()
    {
        using var original = MsalIdentityClientFactoryTests.CreateCertificate();
        var path = Write(original.Export(X509ContentType.Pkcs12, "file-password"));
        _secrets.ResolveAsync("env:CERT_PASSWORD", TestContext.CancellationToken).Returns("file-password");

        using var loaded = await Loader().LoadAsync(Settings() with { CertificatePath = path, SecretReference = "env:CERT_PASSWORD", CertificateThumbprint = "IGNORED" }, TestContext.CancellationToken);

        Assert.AreEqual(original.Thumbprint, loaded.Thumbprint);
        Assert.IsTrue(loaded.HasPrivateKey);
    }

    [TestMethod]
    public async Task Load_FileWithoutPassword_DoesNotResolveSecret()
    {
        using var original = MsalIdentityClientFactoryTests.CreateCertificate();
        var path = Write(original.Export(X509ContentType.Pkcs12));

        using var loaded = await Loader().LoadAsync(Settings() with { CertificatePath = path }, TestContext.CancellationToken);

        Assert.AreEqual(original.Thumbprint, loaded.Thumbprint);
        await _secrets.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Load_UnreadableFile_ThrowsCertificateUnreadable(bool exists)
    {
        var path = exists ? Write([1, 2, 3]) : Path.Combine(_directory, "missing.pfx");

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Loader().LoadAsync(Settings() with { CertificatePath = path }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.CertificateUnreadable, exception.Error.Key);
        Assert.AreEqual(path, exception.Error.Arguments.Single().Value);
        Assert.IsNotNull(exception.InnerException);
    }

    [TestMethod]
    public async Task Load_FileWithoutPrivateKey_ThrowsNoPrivateKey()
    {
        using var original = MsalIdentityClientFactoryTests.CreateCertificate();
        using var publicOnly = X509CertificateLoader.LoadCertificate(original.Export(X509ContentType.Cert));
        var path = Write(new X509Certificate2Collection(publicOnly).Export(X509ContentType.Pkcs12)!);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Loader().LoadAsync(Settings() with { CertificatePath = path }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.CertificateWithoutPrivateKey, exception.Error.Key);
        Assert.AreEqual(original.Thumbprint, exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Load_Thumbprint_FindsCertificateInStore()
    {
        using var original = MsalIdentityClientFactoryTests.CreateCertificate();
        using var persisted = X509CertificateLoader.LoadPkcs12(original.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
        using (var store = OpenStore())
        {
            store.Open(OpenFlags.ReadWrite);
            store.Add(persisted);
        }

        using var loaded = await Loader().LoadAsync(Settings() with { CertificateThumbprint = original.Thumbprint }, TestContext.CancellationToken);

        Assert.AreEqual(original.Thumbprint, loaded.Thumbprint);
        Assert.IsTrue(loaded.HasPrivateKey);
    }

    [TestMethod]
    public async Task Load_UnknownThumbprint_ThrowsCertificateNotFound()
    {
        using (var store = OpenStore())
        {
            store.Open(OpenFlags.ReadWrite);
        }

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Loader().LoadAsync(Settings() with { CertificateThumbprint = "00FF" }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.CertificateNotFound, exception.Error.Key);
        Assert.AreEqual("00FF", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Load_DefaultStore_SearchesCurrentUserPersonalStore()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new CertificateLoader(_secrets).LoadAsync(Settings() with { CertificateThumbprint = "0000000000000000000000000000000000000000" }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.CertificateNotFound, exception.Error.Key);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public async Task Load_NeitherPathNorThumbprint_ThrowsMissingSetting(string? path)
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Loader().LoadAsync(Settings() with { CertificatePath = path }, TestContext.CancellationToken));

        AppOnlyProviderTests.AssertMissing(exception, AuthenticationKind.Certificate, "CertificateThumbprint");
    }

    private static AuthenticationSettings Settings() =>
        new() { Kind = AuthenticationKind.Certificate, TenantId = "t", ClientId = "c" };

    private X509Store OpenStore() => new(_storeName, StoreLocation.CurrentUser);

    private CertificateLoader Loader() => new(_secrets, OpenStore);

    private string Write(byte[] content)
    {
        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".pfx");
        File.WriteAllBytes(path, content);
        return path;
    }
}
