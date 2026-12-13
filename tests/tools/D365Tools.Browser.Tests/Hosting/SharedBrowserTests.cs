// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Hosting;
using D365Tools.Browser.Routing;
using D365Tools.Browser.Tests.Routing;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Browser.Tests.Hosting;

[TestClass]
public sealed class SharedBrowserTests
{
    private static readonly Uri Environment = new("http://crm.example.invalid/orgdev/");
    private static readonly BrowserLimits Limits = new(TimeSpan.FromMinutes(2), 1000);

    private readonly ManualTime _time = new();
    private readonly IProcessMemory _memory = Substitute.For<IProcessMemory>();
    private readonly IPlaywright _playwright = Substitute.For<IPlaywright>();
    private readonly IBrowser _browser = Substitute.For<IBrowser>();
    private readonly IBrowserContext _context = Substitute.For<IBrowserContext>();
    private readonly IPage _page = Substitute.For<IPage>();
    private FakeHandler _handler = null!;
    private EnvironmentClient _client = null!;
    private int _starts;

    [TestInitialize]
    public void Arrange()
    {
        _client = FakeHandler.Client(Answer, out _handler);
        _playwright.Firefox.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions?>()).Returns(_browser);
        _browser.NewContextAsync(Arg.Any<BrowserNewContextOptions?>()).Returns(_context);
        _context.NewPageAsync().Returns(_page);
        _page.ScreenshotAsync(Arg.Any<PageScreenshotOptions?>()).Returns(Png.Of(1600, 1000, 10));
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(false);
        _page.EvaluateAsync<int>(Masking.Script, Arg.Any<object?>()).Returns(4);
    }

    [TestCleanup]
    public void Cleanup() => _client.Dispose();

    [TestMethod]
    public async Task Capture_StartsOnceAndReturnsTheImage()
    {
        await using var browser = Browser();
        Assert.IsFalse(browser.IsRunning);

        var result = await browser.CaptureAsync(Request(), CancellationToken.None);
        await browser.CaptureAsync(Request(), CancellationToken.None);

        Assert.IsTrue(browser.IsRunning);
        Assert.AreEqual(1, _starts);
        Assert.AreEqual(34, result.Png.Length);
        Assert.AreEqual((1600, 1000), (result.Width, result.Height));
        Assert.AreSame(result.Png, result.Preview);
        Assert.AreEqual((1600, 1000), (result.PreviewWidth, result.PreviewHeight));
        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=dashboard", result.RelativeUrl);
        Assert.IsTrue(result.Stable);
        Assert.AreEqual(4, result.MaskedElements);
        await _page.Received(2).CloseAsync();
        await _page.Received(2).GotoAsync("http://crm.example.invalid/orgdev/main.aspx?forceUCI=1&pagetype=dashboard", Arg.Any<PageGotoOptions?>());
        Assert.AreEqual(0, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Capture_InALanguage_SwitchesAndRestores()
    {
        await using var browser = Browser();

        await browser.CaptureAsync(Request() with { Language = 1031 }, CancellationToken.None);

        var patches = _handler.Requests.Where(item => item.Request.Method == HttpMethod.Patch).Select(item => item.Body).ToList();
        CollectionAssert.AreEqual(new[] { "{\"uilanguageid\":1031}", "{\"uilanguageid\":1033}" }, patches);
    }

    [TestMethod]
    public async Task Capture_FailingPage_StillRestoresTheLanguage()
    {
        _page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions?>()).ThrowsAsync(new PlaywrightException("gone"));
        await using var browser = Browser();

        await Assert.ThrowsExactlyAsync<D365Exception>(() => browser.CaptureAsync(Request() with { Language = 1031 }, CancellationToken.None));

        Assert.AreEqual(2, _handler.Requests.Count(item => item.Request.Method == HttpMethod.Patch));
        await _page.Received(1).CloseAsync();
        Assert.IsTrue(browser.IsRunning);
    }

    [TestMethod]
    public async Task Capture_UnexpectedFailure_ClosesTheBrowser()
    {
        _page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions?>()).ThrowsAsync(new InvalidOperationException("crash"));
        await using var browser = Browser();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => browser.CaptureAsync(Request(), CancellationToken.None));

        Assert.IsFalse(browser.IsRunning);
        await _browser.Received(1).CloseAsync();
        _playwright.Received(1).Dispose();
    }

    [TestMethod]
    public async Task Capture_Cancelled_KeepsTheBrowser()
    {
        await using var browser = Browser();
        await browser.CaptureAsync(Request(), CancellationToken.None);
        _page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions?>()).ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => browser.CaptureAsync(Request(), CancellationToken.None));

        Assert.IsTrue(browser.IsRunning);
    }

    [TestMethod]
    public async Task Capture_AboveTheMemoryLimit_ClosesTheBrowser()
    {
        await using var browser = Browser();
        _memory.DescendantBytes(System.Environment.ProcessId).Returns(1000L);
        await browser.CaptureAsync(Request(), CancellationToken.None);
        Assert.IsTrue(browser.IsRunning);

        _memory.DescendantBytes(System.Environment.ProcessId).Returns(1001L);
        await browser.CaptureAsync(Request(), CancellationToken.None);

        Assert.IsFalse(browser.IsRunning);
        await browser.CaptureAsync(Request(), CancellationToken.None);
        Assert.AreEqual(2, _starts);
    }

    [TestMethod]
    public async Task Idle_AfterTheTimeout_ClosesTheBrowser()
    {
        await using var browser = Browser();
        var timer = _time.Timers.Single();
        Assert.AreEqual(Timeout.InfiniteTimeSpan, timer.DueTime);

        await browser.CaptureAsync(Request(), CancellationToken.None);
        Assert.AreEqual(TimeSpan.FromMinutes(2), timer.DueTime);
        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        timer.Fire();
        Assert.IsTrue(browser.IsRunning);

        _time.Advance(TimeSpan.FromTicks(1));
        timer.Fire();
        Assert.IsFalse(browser.IsRunning);
        await _browser.Received(1).CloseAsync();
    }

    [TestMethod]
    public async Task Idle_DuringACapture_WaitsAndKeepsTheBrowser()
    {
        await using var browser = Browser();
        await browser.CaptureAsync(Request(), CancellationToken.None);
        var timer = _time.Timers.Single();
        TimeSpan? dueDuringCapture = null;
        _page.When(page => page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions?>())).Do(_ =>
        {
            dueDuringCapture = timer.DueTime;
            _time.Advance(TimeSpan.FromMinutes(5));
            timer.Fire();
        });

        await browser.CaptureAsync(Request(), CancellationToken.None);

        Assert.AreEqual(Timeout.InfiniteTimeSpan, dueDuringCapture);
        Assert.IsTrue(browser.IsRunning);
        await _browser.DidNotReceive().CloseAsync(Arg.Any<BrowserCloseOptions?>());
        Assert.AreEqual(TimeSpan.FromMinutes(2), timer.DueTime);
    }

    [TestMethod]
    public async Task Dispose_Twice_Completes()
    {
        var browser = Browser();
        await browser.CaptureAsync(Request(), CancellationToken.None);

        await browser.DisposeAsync();
        await browser.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        await _browser.Received(1).CloseAsync(Arg.Any<BrowserCloseOptions?>());
    }

    [TestMethod]
    public async Task Idle_WithoutBrowser_DoesNothing()
    {
        await using var browser = Browser();
        _time.Advance(TimeSpan.FromHours(1));

        _time.Timers.Single().Fire();

        Assert.AreEqual(0, _starts);
    }

    [TestMethod]
    public async Task Dispose_ClosesTheBrowserAndTheTimer()
    {
        var browser = Browser();
        await browser.CaptureAsync(Request(), CancellationToken.None);

        await browser.DisposeAsync();

        Assert.IsFalse(browser.IsRunning);
        Assert.IsTrue(_time.Timers.Single().Disposed);
        _playwright.Received(1).Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, Environment);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => _client.SendAsync(request, CancellationToken.None));
    }

    [TestMethod]
    public async Task Capture_InvalidTarget_StartsNothing()
    {
        await using var browser = Browser();

        await Assert.ThrowsExactlyAsync<D365Exception>(() => browser.CaptureAsync(Request() with { Target = new CaptureTarget { Kind = TargetKind.Form } }, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => browser.CaptureAsync(null!, CancellationToken.None));

        Assert.AreEqual(0, _starts);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, _time.Timers.Single().DueTime);
    }

    [TestMethod]
    public async Task Capture_WhileAnotherRuns_Waits()
    {
        await using var browser = Browser();
        var release = new TaskCompletionSource<IResponse?>();
        _page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions?>()).Returns(release.Task, Task.FromResult<IResponse?>(null));
        var first = browser.CaptureAsync(Request(), CancellationToken.None);
        using var cancellation = new CancellationTokenSource();

        var second = browser.CaptureAsync(Request(), cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => second);
        release.SetResult(null);
        await first;
        await _context.Received(1).NewPageAsync();
    }

    [TestMethod]
    public void Normalize_AddsTheTrailingSlash()
    {
        Assert.AreEqual("http://crm.example.invalid/orgdev/", SharedBrowser.Normalize(new Uri("http://crm.example.invalid/orgdev")).AbsoluteUri);
        var normalized = new Uri("http://crm.example.invalid/orgdev/");
        Assert.AreSame(normalized, SharedBrowser.Normalize(normalized));
    }

    [TestMethod]
    public async Task Create_StartsNothingUntilTheFirstCapture()
    {
        var secrets = Substitute.For<ISecretResolver>();
        var profile = RoutingTests.Profile(AuthenticationKind.Windows, "DOM\\u", "env:PW") with { EnvironmentUrl = new Uri("http://crm.example.invalid/orgdev") };
        await using var browser = SharedBrowser.Create(profile, secrets, IPAddress.Loopback, Limits, new Variables());

        Assert.IsFalse(browser.IsRunning);
        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => browser.CaptureAsync(Request(), CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.NodeMissing, error.Error.Key);
        Assert.IsFalse(browser.IsRunning);
        await secrets.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
        Assert.ThrowsExactly<ArgumentNullException>(() => SharedBrowser.Create(null!, secrets, null, Limits, new Variables()));
    }

    [TestMethod]
    public async Task Session_Start_LaunchesHeadlessFirefoxWithTheRouter()
    {
        await using var session = await BrowserSession.StartAsync(_playwright, Environment, _client);

        Assert.AreSame(_context, session.Context);
        Assert.AreSame(_client, session.Client);
        await _playwright.Firefox.Received(1).LaunchAsync(Arg.Is<BrowserTypeLaunchOptions>(options => options.Headless == true));
        await _browser.Received(1).NewContextAsync(Arg.Is<BrowserNewContextOptions>(options =>
            options.ServiceWorkers == ServiceWorkerPolicy.Block && options.AcceptDownloads == false));
        await _context.Received(1).RouteAsync("**/*", Arg.Any<Func<IRoute, Task>>(), Arg.Any<BrowserContextRouteOptions?>());
    }

    [TestMethod]
    public async Task Session_Route_ForwardsToTheEnvironment()
    {
        Func<IRoute, Task>? handler = null;
        _context.When(context => context.RouteAsync("**/*", Arg.Any<Func<IRoute, Task>>(), Arg.Any<BrowserContextRouteOptions?>()))
            .Do(call => handler = call.ArgAt<Func<IRoute, Task>>(1));
        await using var session = await BrowserSession.StartAsync(_playwright, Environment, _client);
        var route = Substitute.For<IRoute>();
        route.Request.Url.Returns("http://other/");
        route.Request.Method.Returns("GET");

        await handler!(route);

        await route.Received(1).AbortAsync("blockedbyclient");
    }

    [TestMethod]
    [DataRow("Executable doesn't exist at /home/x/firefox", "browser.firefox.notInstalled")]
    [DataRow("Browser closed", "browser.firefox.startFailed")]
    public async Task Session_FailedStart_DisposesAndExplains(string message, string key)
    {
        _playwright.Firefox.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions?>()).ThrowsAsync(new PlaywrightException(message));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => BrowserSession.StartAsync(_playwright, Environment, _client));

        Assert.AreEqual(key, error.Error.Key.Value);
        _playwright.Received(1).Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, Environment);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => _client.SendAsync(request, CancellationToken.None));
    }

    [TestMethod]
    public async Task Session_NotInstalled_NamesTheInstallCommand()
    {
        _playwright.Firefox.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions?>()).ThrowsAsync(new PlaywrightException("Executable doesn't exist"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => BrowserSession.StartAsync(_playwright, Environment, _client));

        Assert.AreEqual("d365tools-mcp browser install", error.Arg("command"));
        Assert.AreEqual(0, error.Error.Arguments.Count - 1);
    }

    [TestMethod]
    public async Task Session_Dispose_ToleratesAGoneBrowser()
    {
        _browser.CloseAsync(Arg.Any<BrowserCloseOptions?>()).ThrowsAsync(new PlaywrightException("closed"));
        var session = await BrowserSession.StartAsync(_playwright, Environment, _client);

        await session.DisposeAsync();

        _playwright.Received(1).Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, Environment);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => _client.SendAsync(request, CancellationToken.None));
    }

    private static CaptureRequest Request() => new()
    {
        Target = new CaptureTarget { Kind = TargetKind.Dashboard },
        Scope = CaptureScope.Viewport,
        Mask = ["name"],
    };

    private static HttpResponseMessage Answer(HttpRequestMessage request) => request.RequestUri!.AbsoluteUri switch
    {
        var uri when uri.EndsWith("RetrieveProvisionedLanguages()", StringComparison.Ordinal) => FakeHandler.Json("{\"RetrieveProvisionedLanguages\":[1033,1031]}"),
        var uri when uri.EndsWith("WhoAmI", StringComparison.Ordinal) => FakeHandler.Json("{\"UserId\":\"11111111-2222-3333-4444-555555555555\"}"),
        var uri when uri.Contains("$select", StringComparison.Ordinal) => FakeHandler.Json("{\"uilanguageid\":1033}"),
        _ => new HttpResponseMessage(HttpStatusCode.NoContent),
    };

    private SharedBrowser Browser() => new(
        Environment,
        async _ =>
        {
            _starts++;
            return await BrowserSession.StartAsync(_playwright, Environment, _client);
        },
        Limits,
        _memory,
        new PageCapturer(TimeProvider.System, TimeSpan.Zero, TimeSpan.FromMilliseconds(1)),
        _time);
}
