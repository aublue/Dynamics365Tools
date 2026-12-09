// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.TokenCache;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Connection.Tests.TokenCache;

[TestClass]
public sealed class TokenCachePersistenceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("d365tools-cache-").FullName;
    private readonly ICacheStorageFactory _factory = Substitute.For<ICacheStorageFactory>();
    private readonly ICacheStorage _storage = Substitute.For<ICacheStorage>();
    private readonly ITokenCache _cache = Substitute.For<ITokenCache>();
    private readonly RecordingLogger _logger = new();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new KeyringTokenCachePersistence(null!, _factory, _logger));
        Assert.ThrowsExactly<ArgumentNullException>(() => new KeyringTokenCachePersistence(Options(), null!, _logger));
        Assert.ThrowsExactly<ArgumentNullException>(() => new KeyringTokenCachePersistence(Options(), _factory, null!));
    }

    [TestMethod]
    public async Task Attach_NullCache_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Persistence(Options()).AttachAsync(null!));
    }

    [TestMethod]
    public async Task Attach_KeyringAvailable_RegistersKeyringStorage()
    {
        StorageCreationProperties? used = null;
        _factory.CreateAsync(Arg.Do<StorageCreationProperties>(p => used = p)).Returns(_storage);

        await Persistence(Options()).AttachAsync(_cache);

        _storage.Received(1).Register(_cache);
        Assert.AreEqual(KeyringTokenCachePersistence.KeyringSchemaName, used!.KeyringSchemaName);
        Assert.AreEqual(KeyringTokenCachePersistence.KeyringLabel, used.KeyringSecretLabel);
        Assert.AreEqual(MsalCacheHelper.LinuxKeyRingDefaultCollection, used.KeyringCollection);
        Assert.AreEqual("Version", used.KeyringAttribute1.Key);
        Assert.AreEqual("1", used.KeyringAttribute1.Value);
        Assert.AreEqual("ProductGroup", used.KeyringAttribute2.Key);
        Assert.AreEqual("D365Tools", used.KeyringAttribute2.Value);
        Assert.IsFalse(used.UseLinuxUnencryptedFallback);
        Assert.AreEqual(Path.Combine(_directory, "msal-token-cache.bin"), used.CacheFilePath);
        Assert.IsEmpty(_logger.Entries);
    }

    [TestMethod]
    public async Task Attach_NoKeyring_ThrowsKeyringUnavailableWithoutFallback()
    {
        var failure = new MsalCachePersistenceException("no keyring");
        _factory.CreateAsync(Arg.Any<StorageCreationProperties>()).ThrowsAsync(failure);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Persistence(Options()).AttachAsync(_cache));

        Assert.AreEqual(ConnectionErrorKeys.KeyringUnavailable, exception.Error.Key);
        Assert.AreSame(failure, exception.InnerException);
        await _factory.Received(1).CreateAsync(Arg.Any<StorageCreationProperties>());
        _storage.DidNotReceiveWithAnyArgs().Register(null!);
    }

    [TestMethod]
    public async Task Attach_KeyringVerificationFails_ThrowsKeyringUnavailable()
    {
        _factory.CreateAsync(Arg.Any<StorageCreationProperties>()).Returns(_storage);
        _storage.When(storage => storage.Verify()).Throw(new MsalCachePersistenceException("no secret service"));

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Persistence(Options()).AttachAsync(_cache));

        Assert.AreEqual(ConnectionErrorKeys.KeyringUnavailable, exception.Error.Key);
        _storage.DidNotReceiveWithAnyArgs().Register(null!);
    }

    [TestMethod]
    public async Task Attach_LibsecretMissing_ThrowsKeyringUnavailable()
    {
        _factory.CreateAsync(Arg.Any<StorageCreationProperties>()).ThrowsAsync(new DllNotFoundException("libsecret-1.so.0"));

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Persistence(Options()).AttachAsync(_cache));

        Assert.AreEqual(ConnectionErrorKeys.KeyringUnavailable, exception.Error.Key);
    }

    [TestMethod]
    public async Task Attach_OtherFailure_IsNotMapped()
    {
        _factory.CreateAsync(Arg.Any<StorageCreationProperties>()).ThrowsAsync(new IOException("disk"));

        await Assert.ThrowsExactlyAsync<IOException>(() => Persistence(Options() with { AllowUnencryptedFallback = true }).AttachAsync(_cache));
    }

    [TestMethod]
    public async Task Attach_NoKeyringWithOptIn_FallsBackToUnencryptedFileAndWarns()
    {
        _factory.CreateAsync(Arg.Is<StorageCreationProperties>(p => !p.UseLinuxUnencryptedFallback))
            .ThrowsAsync(new MsalCachePersistenceException("no keyring"));
        _factory.CreateAsync(Arg.Is<StorageCreationProperties>(p => p.UseLinuxUnencryptedFallback)).Returns(_storage);

        await Persistence(Options() with { AllowUnencryptedFallback = true, CacheFileName = "c.bin" }).AttachAsync(_cache);

        _storage.Received(1).Register(_cache);
        var entry = _logger.Entries.Single();
        Assert.AreEqual(Microsoft.Extensions.Logging.LogLevel.Warning, entry.Level);
        Assert.Contains(Path.Combine(_directory, "c.bin"), entry.Message);
        Assert.Contains("UNENCRYPTED", entry.Message);
    }

    [TestMethod]
    public void UnencryptedProperties_UseFileInCacheDirectory()
    {
        var properties = KeyringTokenCachePersistence.UnencryptedProperties(Options());

        Assert.IsTrue(properties.UseLinuxUnencryptedFallback);
        Assert.AreEqual(Path.Combine(_directory, "msal-token-cache.bin"), properties.CacheFilePath);
    }

    [TestMethod]
    public async Task MsalCacheStorageFactory_UnencryptedFile_PersistsAccountsAcrossApplications()
    {
        using var server = new FakeIdentityServer();
        var properties = KeyringTokenCachePersistence.UnencryptedProperties(Options());
        var first = await RegisteredApplicationAsync(server, properties);
        await first.AcquireTokenByUsernamePassword(["https://contoso.crm.dynamics.com/.default"], FakeIdentityServer.Username, "p")
            .ExecuteAsync(TestContext.CancellationToken);

        var second = await RegisteredApplicationAsync(server, properties);

        Assert.AreEqual(FakeIdentityServer.Username, (await second.GetAccountsAsync()).Single().Username);
        Assert.IsTrue(File.Exists(Path.Combine(_directory, "msal-token-cache.bin")));
    }

    private static async Task<IPublicClientApplication> RegisteredApplicationAsync(FakeIdentityServer server, StorageCreationProperties properties)
    {
        var application = PublicClientApplicationBuilder.Create("public-client")
            .WithAuthority("https://login.microsoftonline.com/organizations/")
            .WithHttpClientFactory(server)
            .Build();
        var storage = await new MsalCacheStorageFactory().CreateAsync(properties);
        storage.Verify();
        storage.Register(application.UserTokenCache);
        return application;
    }

    private TokenCacheOptions Options() => new() { CacheDirectory = _directory };

    private KeyringTokenCachePersistence Persistence(TokenCacheOptions options) => new(options, _factory, _logger);
}
