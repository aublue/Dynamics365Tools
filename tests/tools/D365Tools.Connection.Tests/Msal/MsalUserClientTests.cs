// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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
public sealed class MsalUserClientTests : IDisposable
{
    private const string Scope = "https://contoso.crm.dynamics.com/.default";
    private const string OtherScope = "https://fabrikam.crm.dynamics.com/.default";

    private readonly FakeIdentityServer _server = new();

    // MSAL keeps some state (for example request throttling) process-wide; a client id per test isolates it.
    private readonly string _clientId = "public-client-" + Guid.NewGuid().ToString("N");

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => _server.Dispose();

    [TestMethod]
    public async Task AcquireWithPassword_PostsPasswordGrant()
    {
        var client = await CreateAsync();

        var token = await client.AcquireWithPasswordAsync([Scope], FakeIdentityServer.Username, "p4ssword", TestContext.CancellationToken);

        Assert.AreEqual("fake-access-token", token.Value);
        var form = HttpUtility.ParseQueryString(_server.TokenRequests.Single().Body);
        Assert.AreEqual("password", form["grant_type"]);
        Assert.AreEqual(FakeIdentityServer.Username, form["username"]);
        Assert.AreEqual("p4ssword", form["password"]);
        Assert.AreEqual(_clientId, form["client_id"]);
    }

    [TestMethod]
    public async Task AcquireWithPassword_Error_IsMapped()
    {
        var client = await CreateAsync();
        _server.TokenError = "invalid_grant";

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => client.AcquireWithPasswordAsync([Scope], FakeIdentityServer.Username, "wrong", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.AuthenticationFailed, exception.Error.Key);
    }

    [TestMethod]
    public async Task TryAcquireSilent_NoAccount_ReturnsNull()
    {
        var client = await CreateAsync();

        Assert.IsNull(await client.TryAcquireSilentAsync([Scope], null, TestContext.CancellationToken));
        Assert.IsEmpty(_server.TokenRequests);
    }

    [TestMethod]
    public async Task TryAcquireSilent_CachedAccount_ReturnsCachedToken()
    {
        var client = await SignedInAsync();

        var byName = await client.TryAcquireSilentAsync([Scope], FakeIdentityServer.Username.ToUpperInvariant(), TestContext.CancellationToken);
        var any = await client.TryAcquireSilentAsync([Scope], null, TestContext.CancellationToken);

        Assert.AreEqual("fake-access-token", byName?.Value);
        Assert.AreEqual("fake-access-token", any?.Value);
        Assert.HasCount(1, _server.TokenRequests);
    }

    [TestMethod]
    public async Task TryAcquireSilent_OtherUser_ReturnsNull()
    {
        var client = await SignedInAsync();

        Assert.IsNull(await client.TryAcquireSilentAsync([Scope], "someone@contoso.example", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task TryAcquireSilent_RefreshTokenRejected_ReturnsNull()
    {
        var client = await SignedInAsync();
        _server.TokenError = "invalid_grant";

        Assert.IsNull(await client.TryAcquireSilentAsync([OtherScope], null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task TryAcquireSilent_OtherServiceError_IsMapped()
    {
        var client = await SignedInAsync();
        _server.TokenError = "invalid_client";

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => client.TryAcquireSilentAsync([OtherScope], null, TestContext.CancellationToken));

        Assert.AreEqual("invalid_client", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task AcquireWithDeviceCode_PresentsCodeAndPollsToken()
    {
        var client = await CreateAsync();
        DeviceCodePrompt? shown = null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        CancellationToken passed = default;

        var token = await client.AcquireWithDeviceCodeAsync(
            [Scope],
            (prompt, cancellationToken) =>
            {
                shown = prompt;
                passed = cancellationToken;
                return Task.CompletedTask;
            },
            cancellation.Token);

        Assert.AreEqual("fake-access-token", token.Value);
        Assert.AreEqual("FAKE-CODE", shown?.UserCode);
        Assert.AreEqual(new Uri("https://microsoft.com/devicelogin"), shown?.VerificationUrl);
        Assert.IsGreaterThan(DateTimeOffset.UtcNow, shown!.ExpiresOn);
        Assert.AreEqual(cancellation.Token, passed);
        var form = HttpUtility.ParseQueryString(_server.TokenRequests.Single().Body);
        Assert.AreEqual("fake-device-code", form["device_code"]);
    }

    [TestMethod]
    public async Task AcquireInteractive_OpensBrowserAndRedeemsCode()
    {
        Uri? opened = null;
        var client = await CreateAsync(uri =>
        {
            opened = uri;
            _ = Task.Run(() => CompleteBrowserSignInAsync(uri));
            return Task.CompletedTask;
        });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token = await client.AcquireInteractiveAsync([Scope], FakeIdentityServer.Username, timeout.Token);

        Assert.AreEqual("fake-access-token", token.Value);
        var query = HttpUtility.ParseQueryString(opened!.Query);
        Assert.AreEqual(FakeIdentityServer.Username, query["login_hint"]);
        Assert.StartsWith("http://localhost:", query["redirect_uri"]!);
        var form = HttpUtility.ParseQueryString(_server.TokenRequests.Single().Body);
        Assert.AreEqual("authorization_code", form["grant_type"]);
        Assert.AreEqual("fake-auth-code", form["code"]);
    }

    // The authorize request asks for response_mode=form_post, so the "browser" posts code and state to the loopback listener.
    private static async Task CompleteBrowserSignInAsync(Uri authorizeUrl)
    {
        var query = HttpUtility.ParseQueryString(authorizeUrl.Query);
        using var browser = new HttpClient();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = "fake-auth-code",
            ["state"] = query["state"]!,
        });
        using var response = await browser.PostAsync(new Uri(query["redirect_uri"]!), form);
    }

    private async Task<IUserClient> SignedInAsync()
    {
        var client = await CreateAsync();
        await client.AcquireWithPasswordAsync([Scope], FakeIdentityServer.Username, "p4ssword", TestContext.CancellationToken);
        return client;
    }

    private Task<IUserClient> CreateAsync(Func<Uri, Task>? openBrowser = null)
    {
        var factory = new MsalIdentityClientFactory(
            new MsalOptions { HttpClientFactory = _server, OpenBrowser = openBrowser },
            Substitute.For<ITokenCachePersistence>(),
            NullLogger.Instance);
        return factory.CreateUserClientAsync(new AppRegistration("organizations", _clientId), TestContext.CancellationToken);
    }
}
