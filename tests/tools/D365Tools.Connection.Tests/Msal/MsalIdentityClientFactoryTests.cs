// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.TokenCache;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Identity.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Msal;

[TestClass]
public sealed class MsalIdentityClientFactoryTests : IDisposable
{
    private const string Scope = "https://contoso.crm.dynamics.com/.default";
    private static readonly AppRegistration _app = new(FakeIdentityServer.TenantId, "app-client-id");

    private readonly FakeIdentityServer _server = new();
    private readonly ITokenCachePersistence _cache = Substitute.For<ITokenCachePersistence>();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => _server.Dispose();

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MsalIdentityClientFactory(null!, _cache, NullLogger.Instance));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MsalIdentityClientFactory(new MsalOptions(), null!, NullLogger.Instance));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MsalIdentityClientFactory(new MsalOptions(), _cache, null!));
    }

    [TestMethod]
    public async Task CreateWithSecret_GetToken_PostsClientCredentialsWithSecret()
    {
        var token = await Factory().CreateWithSecret(_app, "s3cret-value").GetTokenAsync([Scope], TestContext.CancellationToken);

        Assert.AreEqual("fake-access-token", token.Value);
        var request = _server.TokenRequests.Single();
        Assert.AreEqual($"https://login.microsoftonline.com/{FakeIdentityServer.TenantId}/oauth2/v2.0/token", request.Uri.GetLeftPart(UriPartial.Path));
        var form = HttpUtility.ParseQueryString(request.Body);
        Assert.AreEqual("client_credentials", form["grant_type"]);
        Assert.AreEqual("app-client-id", form["client_id"]);
        Assert.AreEqual("s3cret-value", form["client_secret"]);
        Assert.AreEqual(Scope, form["scope"]);
    }

    [TestMethod]
    public async Task CreateWithSecret_SecondCall_UsesInMemoryAppCache()
    {
        var provider = Factory().CreateWithSecret(_app, "s3cret-value");

        await provider.GetTokenAsync([Scope], TestContext.CancellationToken);
        await provider.GetTokenAsync([Scope], TestContext.CancellationToken);

        Assert.HasCount(1, _server.TokenRequests);
    }

    [TestMethod]
    public async Task CreateWithSecret_CustomAuthorityHost_IsUsed()
    {
        var factory = Factory(new MsalOptions { AuthorityHost = new Uri("https://login.microsoftonline.us/"), HttpClientFactory = _server });

        await factory.CreateWithSecret(_app, "s3cret-value").GetTokenAsync([Scope], TestContext.CancellationToken);

        Assert.AreEqual("login.microsoftonline.us", _server.TokenRequests.Single().Uri.Host);
    }

    [TestMethod]
    public async Task CreateWithSecret_ServiceError_IsMappedToAuthenticationFailed()
    {
        _server.TokenError = "invalid_client";

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => Factory().CreateWithSecret(_app, "wrong").GetTokenAsync([Scope], TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.AuthenticationFailed, exception.Error.Key);
        Assert.AreEqual("invalid_client", exception.Error.Arguments.Single().Value);
        Assert.IsInstanceOfType<MsalServiceException>(exception.InnerException);
    }

    [TestMethod]
    public async Task CreateWithCertificate_GetToken_PostsSignedClientAssertion()
    {
        using var certificate = CreateCertificate();

        var token = await Factory().CreateWithCertificate(_app, certificate).GetTokenAsync([Scope], TestContext.CancellationToken);

        Assert.AreEqual("fake-access-token", token.Value);
        var form = HttpUtility.ParseQueryString(_server.TokenRequests.Single().Body);
        Assert.AreEqual("app-client-id", form["client_id"]);
        Assert.AreEqual("urn:ietf:params:oauth:client-assertion-type:jwt-bearer", form["client_assertion_type"]);
        Assert.StartsWith("eyJ", form["client_assertion"]!);
        Assert.IsNull(form["client_secret"]);
    }

    [TestMethod]
    public async Task CreateWithAssertion_GetToken_PostsAssertionFromCallback()
    {
        var calls = 0;
        var provider = Factory().CreateWithAssertion(
            _app,
            _ =>
            {
                calls++;
                return Task.FromResult("federated-assertion");
            });

        await provider.GetTokenAsync([Scope], TestContext.CancellationToken);

        var form = HttpUtility.ParseQueryString(_server.TokenRequests.Single().Body);
        Assert.AreEqual("federated-assertion", form["client_assertion"]);
        Assert.AreEqual("client_credentials", form["grant_type"]);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void CreateWithAssertion_NullCallback_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Factory().CreateWithAssertion(_app, null!));
    }

    [TestMethod]
    public void AppOnlyClients_NullApp_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Factory().CreateWithSecret(null!, "secret"));
    }

    // MSAL shares managed identity tokens process-wide, so every test uses its own resource.
    [TestMethod]
    public async Task CreateForManagedIdentity_SystemAssigned_RequestsResourceWithoutClientId()
    {
        var token = await Factory().CreateForManagedIdentity(null).GetTokenAsync(["https://system.crm.dynamics.com/.default"], TestContext.CancellationToken);

        Assert.AreEqual("fake-access-token", token.Value);
        var request = _server.Requests.Single(r => r.Uri.AbsolutePath.Contains("/metadata/identity/oauth2/token", StringComparison.Ordinal));
        var query = HttpUtility.ParseQueryString(request.Uri.Query);
        Assert.AreEqual("https://system.crm.dynamics.com", query["resource"]);
        Assert.IsNull(query["client_id"]);
    }

    [TestMethod]
    public async Task CreateForManagedIdentity_UserAssigned_SendsClientId()
    {
        await Factory().CreateForManagedIdentity("mi-client-id").GetTokenAsync(["https://user.crm.dynamics.com/.default"], TestContext.CancellationToken);

        var request = _server.Requests.Single(r => r.Uri.AbsolutePath.Contains("/metadata/identity/oauth2/token", StringComparison.Ordinal));
        Assert.AreEqual("mi-client-id", HttpUtility.ParseQueryString(request.Uri.Query)["client_id"]);
    }

    [TestMethod]
    public async Task CreateForManagedIdentity_Error_IsMapped()
    {
        _server.TokenError = "invalid_resource";

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => Factory().CreateForManagedIdentity(null).GetTokenAsync(["https://error.crm.dynamics.com/.default"], TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.AuthenticationFailed, exception.Error.Key);
    }

    [TestMethod]
    public void ResourceOf_ScopeWithoutDefaultSuffix_IsUnchanged()
    {
        Assert.AreEqual("https://contoso.crm.dynamics.com/user_impersonation", ManagedIdentityTokenProvider.ResourceOf(["https://contoso.crm.dynamics.com/user_impersonation"]));
        Assert.AreEqual("https://contoso.crm.dynamics.com", ManagedIdentityTokenProvider.ResourceOf([Scope, "other"]));
        Assert.ThrowsExactly<InvalidOperationException>(() => ManagedIdentityTokenProvider.ResourceOf([]));
    }

    [TestMethod]
    public async Task CreateUserClient_AttachesCacheAndConfiguresApplication()
    {
        var client = (MsalUserClient)await Factory().CreateUserClientAsync(new AppRegistration("organizations", "public-client"), TestContext.CancellationToken);

        await _cache.Received(1).AttachAsync(client.Application.UserTokenCache);
        Assert.AreEqual("public-client", client.Application.AppConfig.ClientId);
        Assert.AreEqual("http://localhost", client.Application.AppConfig.RedirectUri);
        Assert.AreEqual("https://login.microsoftonline.com/organizations/", client.Application.Authority);
    }

    [TestMethod]
    public async Task CreateUserClient_NullApp_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Factory().CreateUserClientAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task CreateUserClient_CacheFailure_Propagates()
    {
        var failure = new D365Exception(ConnectionErrorKeys.KeyringUnavailable);
        _cache.AttachAsync(Arg.Any<ITokenCache>()).Returns(Task.FromException(failure));

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Factory().CreateUserClientAsync(_app, TestContext.CancellationToken));

        Assert.AreSame(failure, exception);
    }

    [TestMethod]
    public void Constructor_DefaultOptions_BuildsClientsWithoutNetwork()
    {
        var factory = new MsalIdentityClientFactory(new MsalOptions(), _cache, NullLogger.Instance);

        var provider = (ConfidentialClientTokenProvider)factory.CreateWithSecret(_app, "secret");

        Assert.AreEqual($"https://login.microsoftonline.com/{FakeIdentityServer.TenantId}/", provider.Application.Authority);
        Assert.AreEqual("app-client-id", provider.Application.AppConfig.ClientId);
    }

    internal static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=d365tools-test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
    }

    private MsalIdentityClientFactory Factory(MsalOptions? options = null) =>
        new(options ?? new MsalOptions { HttpClientFactory = _server }, _cache, NullLogger.Instance);
}
