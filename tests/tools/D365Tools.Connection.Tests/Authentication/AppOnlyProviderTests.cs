// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tests.Msal;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Authentication;

[TestClass]
public sealed class AppOnlyProviderTests
{
    private static readonly AppRegistration _app = new("tenant-id", "client-id");

    private readonly IIdentityClientFactory _clients = Substitute.For<IIdentityClientFactory>();
    private readonly ISecretResolver _secrets = Substitute.For<ISecretResolver>();
    private readonly ICertificateLoader _certificates = Substitute.For<ICertificateLoader>();
    private readonly IEnvironmentVariables _environment = Substitute.For<IEnvironmentVariables>();
    private readonly ITokenProvider _tokens = Substitute.For<ITokenProvider>();

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void UnsetVariablesAreNull() => _environment.Read(Arg.Any<string>()).Returns((string?)null);

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientSecretAuthenticationProvider(null!, _secrets));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientSecretAuthenticationProvider(_clients, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CertificateAuthenticationProvider(null!, _certificates));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CertificateAuthenticationProvider(_clients, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FederatedCredentialAuthenticationProvider(null!, _environment));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FederatedCredentialAuthenticationProvider(_clients, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ManagedIdentityAuthenticationProvider(null!));
    }

    [TestMethod]
    public async Task CreateAsync_NullSettings_Throws()
    {
        IAuthenticationProvider[] providers =
        [
            new ClientSecretAuthenticationProvider(_clients, _secrets),
            new CertificateAuthenticationProvider(_clients, _certificates),
            new FederatedCredentialAuthenticationProvider(_clients, _environment),
            new ManagedIdentityAuthenticationProvider(_clients),
        ];

        foreach (var provider in providers)
        {
            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.CreateAsync(null!, TestContext.CancellationToken));
        }
    }

    [TestMethod]
    public async Task ClientSecret_MapsTenantClientAndResolvedSecret()
    {
        _secrets.ResolveAsync("env:SECRET", TestContext.CancellationToken).Returns("s3cret");
        _clients.CreateWithSecret(_app, "s3cret").Returns(_tokens);
        var provider = new ClientSecretAuthenticationProvider(_clients, _secrets);

        var result = await provider.CreateAsync(Settings(AuthenticationKind.ClientSecret) with { SecretReference = "env:SECRET" }, TestContext.CancellationToken);

        Assert.AreSame(_tokens, result);
        Assert.AreEqual(AuthenticationKind.ClientSecret, provider.Kind);
    }

    [TestMethod]
    [DataRow(null, "client-id", "env:S", "TenantId")]
    [DataRow("tenant-id", " ", "env:S", "ClientId")]
    [DataRow("tenant-id", "client-id", null, "SecretReference")]
    public async Task ClientSecret_MissingSetting_Throws(string? tenant, string? client, string? reference, string setting)
    {
        var settings = new AuthenticationSettings { Kind = AuthenticationKind.ClientSecret, TenantId = tenant, ClientId = client, SecretReference = reference };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new ClientSecretAuthenticationProvider(_clients, _secrets).CreateAsync(settings, TestContext.CancellationToken));

        AssertMissing(exception, AuthenticationKind.ClientSecret, setting);
        Assert.IsEmpty(_clients.ReceivedCalls());
    }

    [TestMethod]
    public async Task Certificate_MapsLoadedCertificate()
    {
        using var certificate = MsalIdentityClientFactoryTests.CreateCertificate();
        var settings = Settings(AuthenticationKind.Certificate) with { CertificateThumbprint = "AB" };
        _certificates.LoadAsync(settings, TestContext.CancellationToken).Returns(certificate);
        _clients.CreateWithCertificate(_app, certificate).Returns(_tokens);
        var provider = new CertificateAuthenticationProvider(_clients, _certificates);

        Assert.AreSame(_tokens, await provider.CreateAsync(settings, TestContext.CancellationToken));
        Assert.AreEqual(AuthenticationKind.Certificate, provider.Kind);
    }

    [TestMethod]
    public async Task Certificate_MissingTenant_ThrowsBeforeLoading()
    {
        var settings = Settings(AuthenticationKind.Certificate) with { TenantId = null };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new CertificateAuthenticationProvider(_clients, _certificates).CreateAsync(settings, TestContext.CancellationToken));

        AssertMissing(exception, AuthenticationKind.Certificate, "TenantId");
        await _certificates.DidNotReceiveWithAnyArgs().LoadAsync(null!, default);
    }

    [TestMethod]
    public async Task Federated_ProfilePath_ReadsAssertionFromFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "  header.payload.signature\n", TestContext.CancellationToken);
            _environment.Read(FederatedCredentialAuthenticationProvider.TokenFileVariable).Returns("/other/file");
            Func<CancellationToken, Task<string>>? assertion = null;
            _clients.CreateWithAssertion(_app, Arg.Do<Func<CancellationToken, Task<string>>>(a => assertion = a)).Returns(_tokens);
            var provider = new FederatedCredentialAuthenticationProvider(_clients, _environment);

            var result = await provider.CreateAsync(Settings(AuthenticationKind.FederatedCredential) with { TokenFilePath = path }, TestContext.CancellationToken);

            Assert.AreSame(_tokens, result);
            Assert.AreEqual(AuthenticationKind.FederatedCredential, provider.Kind);
            Assert.AreEqual("header.payload.signature", await assertion!(TestContext.CancellationToken));
            await File.WriteAllTextAsync(path, "rotated", TestContext.CancellationToken);
            Assert.AreEqual("rotated", await assertion(TestContext.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task Federated_NoProfilePath_UsesEnvironmentVariable()
    {
        _environment.Read(FederatedCredentialAuthenticationProvider.TokenFileVariable).Returns("/var/run/token");
        Func<CancellationToken, Task<string>>? assertion = null;
        _clients.CreateWithAssertion(_app, Arg.Do<Func<CancellationToken, Task<string>>>(a => assertion = a)).Returns(_tokens);

        await new FederatedCredentialAuthenticationProvider(_clients, _environment)
            .CreateAsync(Settings(AuthenticationKind.FederatedCredential), TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => assertion!(TestContext.CancellationToken));
        Assert.AreEqual("/var/run/token", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Federated_NoPathAnywhere_ThrowsMissingSetting()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new FederatedCredentialAuthenticationProvider(_clients, _environment)
                .CreateAsync(Settings(AuthenticationKind.FederatedCredential), TestContext.CancellationToken));

        AssertMissing(exception, AuthenticationKind.FederatedCredential, "TokenFilePath");
    }

    [TestMethod]
    public async Task Federated_MissingClientId_ThrowsMissingSetting()
    {
        var settings = Settings(AuthenticationKind.FederatedCredential) with { ClientId = null, TokenFilePath = "/t" };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new FederatedCredentialAuthenticationProvider(_clients, _environment).CreateAsync(settings, TestContext.CancellationToken));

        AssertMissing(exception, AuthenticationKind.FederatedCredential, "ClientId");
    }

    [TestMethod]
    [DataRow("   \n")]
    [DataRow(null)]
    public async Task ReadAssertion_EmptyOrMissingFile_ThrowsFederatedTokenUnreadable(string? content)
    {
        var path = Path.Combine(Path.GetTempPath(), "d365tools-" + Guid.NewGuid().ToString("N"));
        if (content is not null)
        {
            await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);
        }

        try
        {
            var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
                () => FederatedCredentialAuthenticationProvider.ReadAssertionAsync(path, TestContext.CancellationToken));

            Assert.AreEqual(ConnectionErrorKeys.FederatedTokenUnreadable, exception.Error.Key);
            Assert.AreEqual(path, exception.Error.Arguments.Single().Value);
            Assert.IsInstanceOfType<IOException>(exception.InnerException);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task ReadAssertion_Directory_ThrowsFederatedTokenUnreadable()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => FederatedCredentialAuthenticationProvider.ReadAssertionAsync(Path.GetTempPath(), TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.FederatedTokenUnreadable, exception.Error.Key);
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow(" ", null)]
    [DataRow("user-assigned-id", "user-assigned-id")]
    public async Task ManagedIdentity_MapsOptionalClientId(string? clientId, string? expected)
    {
        _clients.CreateForManagedIdentity(expected).Returns(_tokens);
        var provider = new ManagedIdentityAuthenticationProvider(_clients);

        var result = await provider.CreateAsync(new AuthenticationSettings { Kind = AuthenticationKind.ManagedIdentity, ClientId = clientId }, TestContext.CancellationToken);

        Assert.AreSame(_tokens, result);
        Assert.AreEqual(AuthenticationKind.ManagedIdentity, provider.Kind);
    }

    internal static void AssertMissing(D365Exception exception, AuthenticationKind kind, string setting)
    {
        Assert.AreEqual(ConnectionErrorKeys.SettingMissing, exception.Error.Key);
        var arguments = exception.Error.Arguments.ToDictionary(argument => argument.Name, argument => argument.Value);
        Assert.AreEqual(kind, arguments["kind"]);
        Assert.AreEqual(setting, arguments["setting"]);
    }

    private static AuthenticationSettings Settings(AuthenticationKind kind) =>
        new() { Kind = kind, TenantId = "tenant-id", ClientId = "client-id" };
}
