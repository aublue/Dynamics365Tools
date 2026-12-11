// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tests.Profiles;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Authentication;

[TestClass]
public sealed class TokenProviderFactoryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Create_RegisteredKind_DelegatesWithProfileSettings()
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("dev");
        var provider = Substitute.For<IAuthenticationProvider>();
        var other = Substitute.For<IAuthenticationProvider>();
        var tokens = Substitute.For<ITokenProvider>();
        provider.Kind.Returns(AuthenticationKind.InteractiveBrowser);
        other.Kind.Returns(AuthenticationKind.DeviceCode);
        provider.CreateAsync(profile.Authentication, TestContext.CancellationToken).Returns(tokens);

        var result = await new TokenProviderFactory([other, provider]).CreateAsync(profile, TestContext.CancellationToken);

        Assert.AreSame(tokens, result);
    }

    [TestMethod]
    public async Task Create_UnregisteredKind_ThrowsKindUnsupported()
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("dev");

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => new TokenProviderFactory([]).CreateAsync(profile, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.AuthenticationKindUnsupported, exception.Error.Key);
        Assert.AreEqual(AuthenticationKind.InteractiveBrowser, exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Guards_RejectNull()
    {
        Assert.AreEqual("providers", Assert.ThrowsExactly<ArgumentNullException>(() => new TokenProviderFactory(null!)).ParamName);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new TokenProviderFactory([]).CreateAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public void Constructor_DuplicateKind_Throws()
    {
        var first = Substitute.For<IAuthenticationProvider>();
        var second = Substitute.For<IAuthenticationProvider>();

        Assert.ThrowsExactly<ArgumentException>(() => new TokenProviderFactory([first, second]));
    }

    [TestMethod]
    public void CreateAll_CoversEveryTokenKindOnce()
    {
        var providers = AuthenticationProviders.CreateAll(
            Substitute.For<IIdentityClientFactory>(),
            Substitute.For<ISecretResolver>(),
            Substitute.For<ICertificateLoader>(),
            Substitute.For<IEnvironmentVariables>(),
            Substitute.For<IDeviceCodePresenter>(),
            NullLogger.Instance);

        // Windows authentication connects through a service connector, not with tokens.
        CollectionAssert.AreEquivalent(Enum.GetValues<AuthenticationKind>().Where(kind => kind != AuthenticationKind.Windows).ToArray(), providers.Select(provider => provider.Kind).ToArray());
        _ = new TokenProviderFactory(providers);
    }
}
