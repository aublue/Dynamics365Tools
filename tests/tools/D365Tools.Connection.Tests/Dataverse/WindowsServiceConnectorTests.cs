// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.WebApi;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Dataverse;

[TestClass]
public sealed class WindowsServiceConnectorTests
{
    private readonly ISecretResolver _secrets = Substitute.For<ISecretResolver>();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Connect_ResolvesPasswordAndCallsTheWebApiWithNtlmCredentials()
    {
        _secrets.ResolveAsync("env:PW", Arg.Any<CancellationToken>()).Returns("secret");
        using var fake = new FakeWebApi();
        fake.Json(HttpMethod.Get, "WhoAmI", """{"UserId":"11111111-1111-1111-1111-111111111111"}""");
        SocketsHttpHandler? inner = null;
        var connector = new WindowsServiceConnector(_secrets, handler =>
        {
            inner = (SocketsHttpHandler)handler;
            return fake;
        });

        using var service = (IDisposable)await connector.ConnectAsync(Profile("http://server/org/"), TestContext.CancellationToken);
        var whoAmI = (WhoAmIResponse)await ((IOrganizationServiceAsync2)service).ExecuteAsync(new WhoAmIRequest(), TestContext.CancellationToken);

        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), whoAmI.UserId);
        Assert.AreEqual(FakeWebApi.Root + "WhoAmI", fake.Requests.Single().Url);
        var credential = (NetworkCredential)inner!.Credentials!;
        Assert.AreEqual("user", credential.UserName);
        Assert.AreEqual("DOMAIN", credential.Domain);
        Assert.AreEqual("secret", credential.Password);
        Assert.IsTrue(inner.PreAuthenticate);
        Assert.AreEqual(TimeSpan.FromMinutes(10), ((OrganizationWebApiClient)service).Transport.Timeout);
        Assert.IsFalse(inner.AllowAutoRedirect);
        Assert.IsTrue(System.AppContext.TryGetSwitch(WindowsServiceConnector.ManagedNtlmSwitch, out var managed) && managed);
        Assert.AreEqual(AuthenticationKind.Windows, connector.Kind);
    }

    [TestMethod]
    public async Task Connect_MissingSettings_Throw()
    {
        var connector = new WindowsServiceConnector(_secrets);
        var noUser = Profile("http://server/org") with { Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, SecretReference = "env:PW" } };
        var noSecret = Profile("http://server/org") with { Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = "u" } };

        var user = await Assert.ThrowsExactlyAsync<D365Exception>(() => connector.ConnectAsync(noUser, TestContext.CancellationToken));
        var secret = await Assert.ThrowsExactlyAsync<D365Exception>(() => connector.ConnectAsync(noSecret, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.SettingMissing, user.Error.Key);
        Assert.AreEqual("Username", user.Error.Arguments[1].Value);
        Assert.AreEqual("SecretReference", secret.Error.Arguments[1].Value);
        await _secrets.DidNotReceiveWithAnyArgs().ResolveAsync(null!, default);
    }

    [TestMethod]
    public async Task Connect_RealHandler_IsUsedByDefault()
    {
        _secrets.ResolveAsync("env:PW", Arg.Any<CancellationToken>()).Returns("secret");

        using var service = (IDisposable)await new WindowsServiceConnector(_secrets).ConnectAsync(Profile("http://server/org"), TestContext.CancellationToken);

        Assert.IsNotNull(service);
    }

    [TestMethod]
    public async Task Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new WindowsServiceConnector(null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new WindowsServiceConnector(_secrets).ConnectAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow(AuthenticationKind.Windows, "http://server/org", true)]
    [DataRow(AuthenticationKind.Windows, "https://server/org", true)]
    [DataRow(AuthenticationKind.Windows, "ftp://server/org", false)]
    [DataRow(AuthenticationKind.DeviceCode, "http://server/org", false)]
    [DataRow(AuthenticationKind.DeviceCode, "https://server/org", true)]
    public void Validate_AllowsHttpOnlyForWindows(AuthenticationKind kind, string url, bool valid)
    {
        var profile = Profile(url) with { Authentication = new AuthenticationSettings { Kind = kind } };

        var exception = valid ? null : Assert.ThrowsExactly<D365Exception>(() => ProfileValidator.Validate(profile));
        if (valid)
        {
            ProfileValidator.Validate(profile);
        }

        Assert.AreEqual(valid ? null : "EnvironmentUrl", exception?.Error.Arguments[1].Value);
    }

    [TestMethod]
    public void Validate_RelativeUrl_IsInvalid()
    {
        var profile = Profile("http://server/org") with { EnvironmentUrl = new Uri("/org", UriKind.Relative) };

        Assert.ThrowsExactly<D365Exception>(() => ProfileValidator.Validate(profile));
    }

    [TestMethod]
    [DataRow("http://server/org", "http://server/org/api/data/v9.1/")]
    [DataRow("http://server/org/", "http://server/org/api/data/v9.1/")]
    [DataRow("https://server:8443/org?x=1#y", "https://server:8443/org/api/data/v9.1/")]
    [DataRow("http://server", "http://server/api/data/v9.1/")]
    public void ApiRoot_AppendsTheApiPath(string url, string expected)
    {
        Assert.AreEqual(expected, WindowsServiceConnector.ApiRoot(new Uri(url)).AbsoluteUri);
    }

    [TestMethod]
    public void Credential_SplitsDomainOrKeepsUpn()
    {
        var domain = WindowsServiceConnector.Credential(@"CONTOSO\jane", "p");
        var upn = WindowsServiceConnector.Credential("jane@contoso.local", "p");

        Assert.AreEqual("CONTOSO", domain.Domain);
        Assert.AreEqual("jane", domain.UserName);
        Assert.AreEqual("p", domain.Password);
        Assert.AreEqual(string.Empty, upn.Domain);
        Assert.AreEqual("jane@contoso.local", upn.UserName);
        var leading = WindowsServiceConnector.Credential(@"\jane", "p");
        Assert.AreEqual(string.Empty, leading.Domain);
        Assert.AreEqual("jane", leading.UserName);
    }

    [TestMethod]
    public async Task Factory_UsesTheConnectorOfTheKind_WithoutTokens()
    {
        var tokens = Substitute.For<ITokenProviderFactory>();
        var clients = Substitute.For<IServiceClientBuilder>();
        var connector = Substitute.For<IServiceConnector>();
        var service = Substitute.For<IOrganizationServiceAsync2>();
        connector.Kind.Returns(AuthenticationKind.Windows);
        var profile = Profile("http://server/org");
        connector.ConnectAsync(profile, Arg.Any<CancellationToken>()).Returns(service);
        var factory = new DataverseConnectionFactory(tokens, clients, [connector]);

        using var connection = await factory.ConnectAsync(profile, new ConnectionRequest(Write: true), TestContext.CancellationToken);

        Assert.AreSame(service, connection.Service);
        Assert.AreEqual("onprem", connection.ProfileName);
        Assert.IsTrue(connection.Capabilities.CanWrite);
        await tokens.DidNotReceiveWithAnyArgs().CreateAsync(null!, default);
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnectionFactory(tokens, clients, null!));
    }

    [TestMethod]
    public async Task Factory_GuardRunsBeforeTheConnector()
    {
        var connector = Substitute.For<IServiceConnector>();
        connector.Kind.Returns(AuthenticationKind.Windows);
        var factory = new DataverseConnectionFactory(Substitute.For<ITokenProviderFactory>(), Substitute.For<IServiceClientBuilder>(), [connector]);

        await Assert.ThrowsExactlyAsync<D365Exception>(
            () => factory.ConnectAsync(Profile("http://server/org") with { EnvironmentType = EnvironmentType.Prod }, new ConnectionRequest(Write: true), TestContext.CancellationToken));

        await connector.DidNotReceiveWithAnyArgs().ConnectAsync(null!, default);
    }

    private static ConnectionProfile Profile(string url) => new()
    {
        Name = "onprem",
        EnvironmentUrl = new Uri(url),
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = @"DOMAIN\user", SecretReference = "env:PW" },
    };
}
