// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Routing;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Browser.Tests.Routing;

[TestClass]
public sealed class RoutingTests
{
    private static readonly Uri Environment = new("http://crm.example.invalid/orgdev/");

    [TestMethod]
    [DataRow("GET", "http://crm.example.invalid/orgdev/main.aspx", RouteDecision.Forward)]
    [DataRow("POST", "http://CRM.EXAMPLE.INVALID/other/api", RouteDecision.Forward)]
    [DataRow("GET", "http://crm.example.invalid:8080/orgdev/", RouteDecision.Block)]
    [DataRow("GET", "https://crm.example.invalid/orgdev/", RouteDecision.Block)]
    [DataRow("GET", "http://evil.example/orgdev/", RouteDecision.Block)]
    [DataRow("GET", "http://fpc.msedge.net/conf/v2/d365/fpconfig.min.json", RouteDecision.Block)]
    [DataRow("GET", "https://spoprod-a.akamaihd.net/files/fabric/assets/icons/a.woff", RouteDecision.Direct)]
    [DataRow("GET", "https://RES-1.cdn.office.net/files/fabric/assets/icons/a.woff", RouteDecision.Direct)]
    [DataRow("POST", "https://res-1.cdn.office.net/files/fabric/assets/icons/a.woff", RouteDecision.Block)]
    [DataRow("GET", "http://res-1.cdn.office.net/files/fabric/assets/icons/a.woff", RouteDecision.Block)]
    [DataRow("GET", "https://res-1.cdn.office.net/files/other/a.js", RouteDecision.Block)]
    [DataRow("GET", "https://cdn.office.net/files/fabric/assets/a.woff", RouteDecision.Block)]
    public void Decide_ForwardsTheEnvironmentAndLoadsOnlyIconFontsDirectly(string method, string url, RouteDecision expected)
    {
        Assert.AreEqual(expected, EnvironmentRouter.Decide(Environment, method, new Uri(url)));
    }

    [TestMethod]
    public void Decide_RelativeUrl_IsBlocked()
    {
        Assert.AreEqual(RouteDecision.Block, EnvironmentRouter.Decide(Environment, "GET", new Uri("main.aspx", UriKind.Relative)));
    }

    [TestMethod]
    public async Task Handle_Forward_SendsTheRequestAndFulfillsTheResponse()
    {
        using var client = FakeHandler.Client(
            _ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Created) { Content = new ByteArrayContent([1, 2, 3]) };
                response.Headers.Add("Set-Cookie", ["a=1", "b=2"]);
                response.Headers.Add("X-Multi", ["x", "y"]);
                response.Headers.Add("WWW-Authenticate", "NTLM abc");
                response.Headers.Add("Connection", "keep-alive");
                response.Content.Headers.Add("Content-Type", "text/plain");
                return response;
            },
            out var handler);
        var route = Route("POST", "http://crm.example.invalid/orgdev/api/data", Encoding.UTF8.GetBytes("{\"a\":1}"), new()
        {
            ["host"] = "crm.example.invalid",
            ["authorization"] = "Negotiate x",
            ["content-type"] = "application/json",
            ["cookie"] = "ReqClientId=1",
            ["x-custom"] = "yes",
            ["accept-encoding"] = "gzip",
            ["keep-alive"] = "timeout=5",
            ["transfer-encoding"] = "chunked",
            ["connection"] = "keep-alive",
            ["content-length"] = "7",
        });
        RouteFulfillOptions? fulfilled = null;
        route.When(r => r.FulfillAsync(Arg.Any<RouteFulfillOptions>())).Do(call => fulfilled = call.Arg<RouteFulfillOptions>());

        await new EnvironmentRouter(Environment, client).HandleAsync(route);

        var (request, body) = handler.Requests.Single();
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("http://crm.example.invalid/orgdev/api/data", request.RequestUri!.AbsoluteUri);
        Assert.AreEqual("{\"a\":1}", body);
        Assert.AreEqual("application/json", request.Content!.Headers.ContentType!.MediaType);
        Assert.AreEqual("ReqClientId=1", request.Headers.GetValues("cookie").Single());
        Assert.AreEqual("yes", request.Headers.GetValues("x-custom").Single());
        Assert.IsNull(request.Headers.Authorization);
        Assert.IsNull(request.Headers.Host);
        foreach (var skipped in new[] { "accept-encoding", "keep-alive", "transfer-encoding", "connection" })
        {
            Assert.IsFalse(request.Headers.Contains(skipped), skipped);
        }

        Assert.IsNotNull(fulfilled);
        Assert.AreEqual(201, fulfilled.Status);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, fulfilled.BodyBytes);
        var headers = fulfilled.Headers!.ToDictionary(header => header.Key.ToLowerInvariant(), header => header.Value);
        Assert.AreEqual("a=1\nb=2", headers["set-cookie"]);
        Assert.AreEqual("x, y", headers["x-multi"]);
        Assert.AreEqual("text/plain", headers["content-type"]);
        Assert.IsFalse(headers.ContainsKey("www-authenticate"));
        Assert.IsFalse(headers.ContainsKey("connection"));
        Assert.IsFalse(headers.ContainsKey("content-length"));
    }

    [TestMethod]
    public async Task Handle_ForwardGet_HasNoBody()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        var route = Route("GET", "http://crm.example.invalid/orgdev/main.aspx", null, new() { ["content-type"] = "text/html" });

        await new EnvironmentRouter(Environment, client).HandleAsync(route);

        Assert.IsNull(handler.Requests.Single().Request.Content);
        await route.Received(1).FulfillAsync(Arg.Is<RouteFulfillOptions>(options => options.Status == 200));
    }

    [TestMethod]
    public async Task Handle_UnreachableEnvironment_AbortsTheRequest()
    {
        foreach (var failure in new Exception[] { new HttpRequestException("down"), new TaskCanceledException("slow") })
        {
            using var client = FakeHandler.Client(_ => throw failure, out _);
            var route = Route("GET", "http://crm.example.invalid/orgdev/main.aspx", null, []);

            await new EnvironmentRouter(Environment, client).HandleAsync(route);

            await route.Received(1).AbortAsync("failed");
            await route.DidNotReceiveWithAnyArgs().FulfillAsync(default);
        }
    }

    [TestMethod]
    public async Task Handle_IconFont_ContinuesWithoutTheClient()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        var route = Route("GET", "https://res-1.cdn.office.net/files/fabric/assets/icons/a.woff", null, []);

        await new EnvironmentRouter(Environment, client).HandleAsync(route);

        await route.Received(1).ContinueAsync();
        Assert.AreEqual(0, handler.Requests.Count);
    }

    [TestMethod]
    public async Task Handle_OtherHost_IsAborted()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        var route = Route("GET", "http://fpc.msedge.net/conf", null, []);

        await new EnvironmentRouter(Environment, client).HandleAsync(route);

        await route.Received(1).AbortAsync("blockedbyclient");
        Assert.AreEqual(0, handler.Requests.Count);
    }

    [TestMethod]
    public void Router_Arguments_AreRequired()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out _);
        Assert.ThrowsExactly<ArgumentNullException>(() => new EnvironmentRouter(null!, client));
        Assert.ThrowsExactly<ArgumentNullException>(() => new EnvironmentRouter(Environment, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => EnvironmentRouter.Decide(null!, "GET", Environment));
        Assert.ThrowsExactly<ArgumentNullException>(() => EnvironmentRouter.Decide(Environment, "GET", null!));
        Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new EnvironmentRouter(Environment, client).HandleAsync(null!)).Wait();
    }

    [TestMethod]
    public async Task Client_WithHostAddress_ConnectsToTheAddressAndKeepsTheHost()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out var handler, IPAddress.Parse("192.0.2.10"));
        using var first = new HttpRequestMessage(HttpMethod.Get, "http://crm.example.invalid/orgdev/main.aspx?x=1");
        using var second = new HttpRequestMessage(HttpMethod.Get, "http://crm.example.invalid:8080/org/");

        await client.SendAsync(first, CancellationToken.None);
        await client.SendAsync(second, CancellationToken.None);

        Assert.AreEqual("http://192.0.2.10/orgdev/main.aspx?x=1", handler.Requests[0].Request.RequestUri!.AbsoluteUri);
        Assert.AreEqual("crm.example.invalid", handler.Requests[0].Request.Headers.Host);
        Assert.AreEqual("http://192.0.2.10:8080/org/", handler.Requests[1].Request.RequestUri!.AbsoluteUri);
        Assert.AreEqual("crm.example.invalid:8080", handler.Requests[1].Request.Headers.Host);
    }

    [TestMethod]
    public async Task Client_WithoutHostAddress_SendsAsIs()
    {
        using var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://crm.example.invalid/orgdev/");

        await client.SendAsync(request, CancellationToken.None);

        Assert.AreEqual("http://crm.example.invalid/orgdev/", handler.Requests[0].Request.RequestUri!.AbsoluteUri);
        Assert.IsNull(handler.Requests[0].Request.Headers.Host);
        using var mapped = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out _, IPAddress.Loopback);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => mapped.SendAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    public async Task Client_Dispose_DisposesTheHttpClient()
    {
        var client = FakeHandler.Client(_ => new HttpResponseMessage(HttpStatusCode.OK), out _);
        client.Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://crm.example.invalid/");

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.SendAsync(request, CancellationToken.None));
    }

    [TestMethod]
    public async Task Client_Create_ForWindows_UsesTheResolvedPassword()
    {
        var secrets = Substitute.For<ISecretResolver>();
        secrets.ResolveAsync("env:PW", Arg.Any<CancellationToken>()).Returns("secret");
        AppContext.SetSwitch(WindowsServiceConnector.ManagedNtlmSwitch, false);

        using var client = await EnvironmentClient.CreateAsync(Profile(AuthenticationKind.Windows, "DOM\\user", "env:PW"), secrets, null, CancellationToken.None);

        Assert.AreEqual(TimeSpan.FromMinutes(3), client.Timeout);
        Assert.AreEqual(TimeSpan.FromMinutes(3), EnvironmentClient.RequestTimeout);
        Assert.IsTrue(AppContext.TryGetSwitch(WindowsServiceConnector.ManagedNtlmSwitch, out var managed) && managed);
        await secrets.Received(1).ResolveAsync("env:PW", Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public void Client_Handler_HasTheCredentialsAndNoRedirectsOrCookies()
    {
        using var handler = EnvironmentClient.Handler("DOM\\user", "secret");

        var credential = (NetworkCredential)handler.Credentials!;
        Assert.AreEqual("user", credential.UserName);
        Assert.AreEqual("DOM", credential.Domain);
        Assert.AreEqual("secret", credential.Password);
        Assert.IsFalse(handler.AllowAutoRedirect);
        Assert.IsFalse(handler.UseCookies);
    }

    [TestMethod]
    [DataRow(AuthenticationKind.InteractiveBrowser, "u", "env:PW")]
    [DataRow(AuthenticationKind.Windows, null, "env:PW")]
    [DataRow(AuthenticationKind.Windows, "u", null)]
    public async Task Client_Create_OtherKinds_AreUnsupported(AuthenticationKind kind, string? user, string? secret)
    {
        var secrets = Substitute.For<ISecretResolver>();

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => EnvironmentClient.CreateAsync(Profile(kind, user, secret), secrets, null, CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.AuthenticationUnsupported, error.Error.Key);
        Assert.AreEqual(kind.ToString(), error.Arg("kind"));
        await secrets.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [TestMethod]
    public async Task Client_Create_Arguments_AreRequired()
    {
        var secrets = Substitute.For<ISecretResolver>();
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => EnvironmentClient.CreateAsync(null!, secrets, null, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => EnvironmentClient.CreateAsync(Profile(AuthenticationKind.Windows, "u", "env:PW"), null!, null, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => new EnvironmentClient(null!, null));
    }

    internal static ConnectionProfile Profile(AuthenticationKind kind, string? user, string? secret) => new()
    {
        Name = "p",
        EnvironmentUrl = Environment,
        EnvironmentType = EnvironmentType.Dev,
        Authentication = new AuthenticationSettings { Kind = kind, Username = user, SecretReference = secret },
    };

    private static IRoute Route(string method, string url, byte[]? body, Dictionary<string, string> headers)
    {
        var request = Substitute.For<IRequest>();
        request.Method.Returns(method);
        request.Url.Returns(url);
        request.PostDataBuffer.Returns(body);
        request.AllHeadersAsync().Returns(headers);
        var route = Substitute.For<IRoute>();
        route.Request.Returns(request);
        return route;
    }
}
