// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Authentication;

[TestClass]
public sealed class UserProviderTests
{
    private static readonly string[] _scopes = ["https://contoso.crm.dynamics.com/.default"];
    private static readonly AccessToken _cached = new("cached", DateTimeOffset.UtcNow.AddHours(1));
    private static readonly AccessToken _fresh = new("fresh", DateTimeOffset.UtcNow.AddHours(1));

    private readonly IIdentityClientFactory _clients = Substitute.For<IIdentityClientFactory>();
    private readonly ISecretResolver _secrets = Substitute.For<ISecretResolver>();
    private readonly IUserClient _user = Substitute.For<IUserClient>();
    private readonly IDeviceCodePresenter _presenter = Substitute.For<IDeviceCodePresenter>();

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Initialize()
    {
        _clients.CreateUserClientAsync(Arg.Any<AppRegistration>(), Arg.Any<CancellationToken>()).Returns(_user);
    }

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new InteractiveBrowserAuthenticationProvider(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceCodeAuthenticationProvider(null!, _presenter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceCodeAuthenticationProvider(_clients, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UsernamePasswordAuthenticationProvider(null!, _secrets, NullLogger.Instance));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UsernamePasswordAuthenticationProvider(_clients, null!, NullLogger.Instance));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UsernamePasswordAuthenticationProvider(_clients, _secrets, null!));
    }

    [TestMethod]
    public async Task CreateAsync_NullSettings_Throws()
    {
        foreach (var provider in Providers())
        {
            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.CreateAsync(null!, TestContext.CancellationToken));
        }
    }

    [TestMethod]
    public void Kinds_AreDistinct()
    {
        CollectionAssert.AreEqual(
            new[] { AuthenticationKind.InteractiveBrowser, AuthenticationKind.DeviceCode, AuthenticationKind.UsernamePassword },
            Providers().Select(provider => provider.Kind).ToArray());
    }

    [TestMethod]
    [DataRow(null, "organizations")]
    [DataRow(" ", "organizations")]
    [DataRow("contoso.example", "contoso.example")]
    public async Task Interactive_MapsAppRegistration(string? tenant, string expectedTenant)
    {
        await new InteractiveBrowserAuthenticationProvider(_clients)
            .CreateAsync(new AuthenticationSettings { Kind = AuthenticationKind.InteractiveBrowser, TenantId = tenant, ClientId = "public-client" }, TestContext.CancellationToken);

        await _clients.Received(1).CreateUserClientAsync(new AppRegistration(expectedTenant, "public-client"), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task UserFlows_MissingClientId_Throw()
    {
        foreach (var provider in Providers())
        {
            var settings = new AuthenticationSettings { Kind = provider.Kind, Username = "u", SecretReference = "env:P" };

            var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => provider.CreateAsync(settings, TestContext.CancellationToken));

            AppOnlyProviderTests.AssertMissing(exception, provider.Kind, "ClientId");
        }
    }

    [TestMethod]
    public async Task Interactive_CachedToken_IsReturnedWithoutSignIn()
    {
        _user.TryAcquireSilentAsync(_scopes, "user@contoso.example", TestContext.CancellationToken).Returns(_cached);
        var tokens = await new InteractiveBrowserAuthenticationProvider(_clients).CreateAsync(UserSettings(AuthenticationKind.InteractiveBrowser), TestContext.CancellationToken);

        var token = await tokens.GetTokenAsync(_scopes, TestContext.CancellationToken);

        Assert.AreSame(_cached, token);
        await _user.DidNotReceiveWithAnyArgs().AcquireInteractiveAsync(default!, default, default);
    }

    [TestMethod]
    public async Task Interactive_NoCachedToken_SignsInWithLoginHint()
    {
        _user.AcquireInteractiveAsync(_scopes, "user@contoso.example", TestContext.CancellationToken).Returns(_fresh);
        var tokens = await new InteractiveBrowserAuthenticationProvider(_clients).CreateAsync(UserSettings(AuthenticationKind.InteractiveBrowser), TestContext.CancellationToken);

        Assert.AreSame(_fresh, await tokens.GetTokenAsync(_scopes, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task DeviceCode_NoCachedToken_SignsInWithPresenter()
    {
        var prompt = new DeviceCodePrompt("CODE", new Uri("https://microsoft.com/devicelogin"), DateTimeOffset.UtcNow);
        _user.AcquireWithDeviceCodeAsync(_scopes, Arg.Any<Func<DeviceCodePrompt, CancellationToken, Task>>(), TestContext.CancellationToken)
            .Returns(async call =>
            {
                await call.Arg<Func<DeviceCodePrompt, CancellationToken, Task>>()(prompt, TestContext.CancellationToken);
                return _fresh;
            });
        var provider = new DeviceCodeAuthenticationProvider(_clients, _presenter);
        var tokens = await provider.CreateAsync(UserSettings(AuthenticationKind.DeviceCode), TestContext.CancellationToken);

        Assert.AreSame(_fresh, await tokens.GetTokenAsync(_scopes, TestContext.CancellationToken));
        await _presenter.Received(1).PresentAsync(prompt, TestContext.CancellationToken);
        await _user.Received(1).TryAcquireSilentAsync(_scopes, "user@contoso.example", TestContext.CancellationToken);
        await _clients.Received(1).CreateUserClientAsync(new AppRegistration("tenant", "public-client"), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task UsernamePassword_MapsUsernameAndResolvedPasswordAndWarns()
    {
        var logger = new RecordingLogger();
        _secrets.ResolveAsync("env:PASSWORD", TestContext.CancellationToken).Returns("p4ss");
        _user.AcquireWithPasswordAsync(_scopes, "user@contoso.example", "p4ss", TestContext.CancellationToken).Returns(_fresh);
        var provider = new UsernamePasswordAuthenticationProvider(_clients, _secrets, logger);

        var tokens = await provider.CreateAsync(UserSettings(AuthenticationKind.UsernamePassword) with { SecretReference = "env:PASSWORD" }, TestContext.CancellationToken);

        Assert.AreSame(_fresh, await tokens.GetTokenAsync(_scopes, TestContext.CancellationToken));
        await _user.Received(1).TryAcquireSilentAsync(_scopes, "user@contoso.example", TestContext.CancellationToken);
        await _clients.Received(1).CreateUserClientAsync(new AppRegistration("tenant", "public-client"), TestContext.CancellationToken);
        Assert.AreEqual(LogLevel.Warning, logger.Entries.Single().Level);
        Assert.Contains("discouraged", logger.Entries.Single().Message);
    }

    [TestMethod]
    [DataRow(null, "env:P", "Username")]
    [DataRow("user", null, "SecretReference")]
    public async Task UsernamePassword_MissingSetting_Throws(string? username, string? reference, string setting)
    {
        var settings = new AuthenticationSettings { Kind = AuthenticationKind.UsernamePassword, ClientId = "c", Username = username, SecretReference = reference };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => new UsernamePasswordAuthenticationProvider(_clients, _secrets, NullLogger.Instance).CreateAsync(settings, TestContext.CancellationToken));

        AppOnlyProviderTests.AssertMissing(exception, AuthenticationKind.UsernamePassword, setting);
        await _clients.DidNotReceiveWithAnyArgs().CreateUserClientAsync(default!, default);
    }

    [TestMethod]
    public async Task UserTokenProvider_ConcurrentCalls_SignInOnce()
    {
        var release = new TaskCompletionSource();
        var signIns = 0;
        AccessToken? afterSignIn = null;
        _user.TryAcquireSilentAsync(_scopes, null, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(afterSignIn));
        var provider = new UserTokenProvider(_user, null, async (_, _, _) =>
        {
            signIns++;
            await release.Task;
            afterSignIn = _fresh;
            return _fresh;
        });

        var first = provider.GetTokenAsync(_scopes, TestContext.CancellationToken);
        var second = provider.GetTokenAsync(_scopes, TestContext.CancellationToken);
        Assert.IsFalse(second.IsCompleted);
        release.SetResult();

        Assert.AreSame(_fresh, await first);
        Assert.AreSame(_fresh, await second);
        Assert.AreEqual(1, signIns);
    }

    [TestMethod]
    public async Task UserTokenProvider_SignInFails_ReleasesGate()
    {
        var calls = 0;
        var provider = new UserTokenProvider(_user, null, (_, _, _) =>
        {
            calls++;
            return calls == 1 ? Task.FromException<AccessToken>(new D365Exception(ConnectionErrorKeys.AuthenticationFailed)) : Task.FromResult(_fresh);
        });

        await Assert.ThrowsExactlyAsync<D365Exception>(() => provider.GetTokenAsync(_scopes, TestContext.CancellationToken));

        Assert.AreSame(_fresh, await provider.GetTokenAsync(_scopes, TestContext.CancellationToken));
    }

    private static AuthenticationSettings UserSettings(AuthenticationKind kind) =>
        new() { Kind = kind, TenantId = "tenant", ClientId = "public-client", Username = "user@contoso.example" };

    private IEnumerable<IAuthenticationProvider> Providers() =>
    [
        new InteractiveBrowserAuthenticationProvider(_clients),
        new DeviceCodeAuthenticationProvider(_clients, _presenter),
        new UsernamePasswordAuthenticationProvider(_clients, _secrets, NullLogger.Instance),
    ];
}
