// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Browser.Tests.Capture;

[TestClass]
public sealed class PageCapturerTests
{
    private static readonly Uri Environment = new("http://crm.example.invalid/orgdev/");
    private static readonly PagePlan Plan = new("main.aspx?x=1", "#ready", "#tab", "#element");
    private static readonly byte[] PagePng = Png.Of(10, 10);
    private static readonly byte[] ElementPng = Png.Of(5, 5);

    private readonly IPage _page = Substitute.For<IPage>();
    private readonly ILocator _ready = Substitute.For<ILocator>();
    private readonly ILocator _tab = Substitute.For<ILocator>();
    private readonly ILocator _element = Substitute.For<ILocator>();
    private readonly ILocator _marked = Substitute.For<ILocator>();
    private PageScreenshotOptions? _pageOptions;
    private LocatorScreenshotOptions? _elementOptions;

    [TestInitialize]
    public void Arrange()
    {
        _page.Locator("#ready").First.Returns(_ready);
        _page.Locator("#tab").First.Returns(_tab);
        _page.Locator("#element").Filter(Arg.Is<LocatorFilterOptions>(options => options.Visible == true)).First.Returns(_element);
        _page.Locator(Masking.MarkedSelector).Returns(_marked);
        _element.CountAsync().Returns(1);
        _page.ScreenshotAsync(Arg.Do<PageScreenshotOptions>(options => _pageOptions = options)).Returns(PagePng);
        _element.ScreenshotAsync(Arg.Do<LocatorScreenshotOptions>(options => _elementOptions = options)).Returns(ElementPng);
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(false);
    }

    [TestMethod]
    public async Task Capture_Element_OpensWaitsSelectsAndCrops()
    {
        var (png, stable, masked) = await Capturer().CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None);

        Assert.AreSame(ElementPng, png);
        Assert.IsTrue(stable);
        Assert.AreEqual(0, masked);
        Received.InOrder(() =>
        {
            _page.SetViewportSizeAsync(1200, 700);
            _page.GotoAsync("http://crm.example.invalid/orgdev/main.aspx?x=1", Arg.Is<PageGotoOptions>(options => options.Timeout == 20_000));
            _ready.WaitForAsync(Arg.Is<LocatorWaitForOptions>(options => options.State == WaitForSelectorState.Visible && options.Timeout == 20_000));
            _tab.ClickAsync(Arg.Is<LocatorClickOptions>(options => options.Timeout == 20_000));
            _element.ScreenshotAsync(Arg.Any<LocatorScreenshotOptions>());
        });
        Assert.IsNull(_elementOptions!.Mask);
        Assert.AreEqual("#000000", _elementOptions.MaskColor);
        Assert.AreEqual("[data-id='notificationWrapper'] { display: none !important; }", _elementOptions.Style);
        Assert.AreEqual(ScreenshotAnimations.Disabled, _elementOptions.Animations);
        Assert.AreEqual(ScreenshotType.Png, _elementOptions.Type);
        Assert.AreEqual(20_000, _elementOptions.Timeout);
        await _page.DidNotReceiveWithAnyArgs().EvaluateAsync<int>(default!, default);
    }

    [TestMethod]
    public async Task Capture_WithMask_MarksAndPaintsOver()
    {
        _page.EvaluateAsync<int>(Masking.Script, Arg.Any<object?>()).Returns(3);

        var (_, _, masked) = await Capturer().CaptureAsync(_page, Environment, Plan, Request() with { Mask = ["name"], HideNotifications = false }, CancellationToken.None);

        Assert.AreEqual(3, masked);
        await _page.Received(1).EvaluateAsync<int>(Masking.Script, Arg.Is<object?>(argument => ((string[])((Dictionary<string, object>)argument!)["columns"])[0] == "name"));
        CollectionAssert.AreEqual(new[] { _marked }, (ILocator[])_elementOptions!.Mask!);
        Assert.IsNull(_elementOptions.Style);
    }

    [TestMethod]
    public async Task Capture_TitleOnly_IsMaskedToo()
    {
        _page.EvaluateAsync<int>(Masking.Script, Arg.Any<object?>()).Returns(1);

        var (_, _, masked) = await Capturer().CaptureAsync(_page, Environment, Plan, Request() with { MaskTitle = true }, CancellationToken.None);

        Assert.AreEqual(1, masked);
        Assert.IsTrue((bool)((Dictionary<string, object>)_page.ReceivedCalls().Single(call => call.GetMethodInfo().Name == "EvaluateAsync" && (string)call.GetArguments()[0]! == Masking.Script).GetArguments()[1]!)["title"]);
    }

    [TestMethod]
    public async Task Capture_MaskWithoutMatches_PaintsNothing()
    {
        _page.EvaluateAsync<int>(Masking.Script, Arg.Any<object?>()).Returns(0);

        await Capturer().CaptureAsync(_page, Environment, Plan, Request() with { Mask = ["name"] }, CancellationToken.None);

        Assert.IsNull(_elementOptions!.Mask);
    }

    [TestMethod]
    [DataRow(CaptureScope.Viewport, false)]
    [DataRow(CaptureScope.FullPage, true)]
    public async Task Capture_PageScopes_TakeThePage(CaptureScope scope, bool fullPage)
    {
        var (png, _, _) = await Capturer().CaptureAsync(_page, Environment, Plan, Request() with { Scope = scope }, CancellationToken.None);

        Assert.AreSame(PagePng, png);
        Assert.AreEqual(fullPage, _pageOptions!.FullPage);
        Assert.AreEqual("#000000", _pageOptions.MaskColor);
        Assert.AreEqual("[data-id='notificationWrapper'] { display: none !important; }", _pageOptions.Style);
        Assert.AreEqual(ScreenshotAnimations.Disabled, _pageOptions.Animations);
        Assert.AreEqual(ScreenshotType.Png, _pageOptions.Type);
        Assert.AreEqual(20_000, _pageOptions.Timeout);
        Assert.IsNull(_pageOptions.Mask);
    }

    [TestMethod]
    public async Task Capture_PlanWithoutElementOrTab_TakesThePage()
    {
        var plan = Plan with { TabSelector = null, ElementSelector = null };
        _page.EvaluateAsync<int>(Masking.Script, Arg.Any<object?>()).Returns(2);

        var (png, _, _) = await Capturer().CaptureAsync(_page, Environment, plan, Request() with { Mask = ["a"] }, CancellationToken.None);

        Assert.AreSame(PagePng, png);
        Assert.IsFalse(_pageOptions!.FullPage!.Value);
        CollectionAssert.AreEqual(new[] { _marked }, (ILocator[])_pageOptions.Mask!);
        await _tab.DidNotReceiveWithAnyArgs().ClickAsync(default);
    }

    [TestMethod]
    public async Task Capture_MissingElement_Fails()
    {
        _element.CountAsync().Returns(0);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Capturer().CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.ElementNotFound, error.Error.Key);
        Assert.AreEqual("#element", error.Arg("element"));
    }

    [TestMethod]
    public async Task Capture_FailedNavigation_NamesThePage()
    {
        _page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>()).ThrowsAsync(new PlaywrightException("NS_ERROR_ABORT"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Capturer().CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.NavigationFailed, error.Error.Key);
        Assert.AreEqual("main.aspx?x=1", error.Arg("page"));
    }

    [TestMethod]
    public async Task Capture_Timeout_ReportsTheSeconds()
    {
        _ready.WaitForAsync(Arg.Any<LocatorWaitForOptions>()).ThrowsAsync(new TimeoutException("slow"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => Capturer().CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.Timeout, error.Error.Key);
        Assert.AreEqual(20, error.Arg("seconds"));
    }

    [TestMethod]
    public async Task Capture_ProgressThatEnds_WaitsForIt()
    {
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(true, true, false);

        var (_, stable, _) = await Capturer().CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None);

        Assert.IsTrue(stable);
        await _page.Received(3).EvaluateAsync<bool>(PageCapturer.ProgressScript);
    }

    [TestMethod]
    public async Task Capture_PageThatNeverSettles_IsCapturedAsUnstable()
    {
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(true);
        var capturer = new PageCapturer(TimeProvider.System, TimeSpan.Zero, TimeSpan.FromMilliseconds(5));

        var (png, stable, _) = await capturer.CaptureAsync(_page, Environment, Plan, Request() with { Timeout = TimeSpan.FromMilliseconds(100) }, CancellationToken.None);

        Assert.IsFalse(stable);
        Assert.AreSame(ElementPng, png);
    }

    [TestMethod]
    public async Task Capture_Timeout_IsSharedByNavigationAndWaiting()
    {
        var time = new JumpingTime();
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(true);
        _page.When(page => page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>())).Do(_ => time.Advance(TimeSpan.FromSeconds(15)));
        var capturer = new PageCapturer(time, TimeSpan.Zero, TimeSpan.FromSeconds(1));

        var (_, stable, _) = await capturer.CaptureAsync(_page, Environment, Plan, Request(), CancellationToken.None);

        Assert.IsFalse(stable);
        await _page.Received(6).EvaluateAsync<bool>(PageCapturer.ProgressScript);
    }

    [TestMethod]
    public async Task Capture_RunningRequests_WaitForQuiet()
    {
        var request = Substitute.For<IRequest>();
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(false);
        _page.When(page => page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>()))
            .Do(_ => _page.Request += Raise.Event<EventHandler<IRequest>>(_page, request));
        var capturer = new PageCapturer(TimeProvider.System, TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(5));

        var (_, stable, _) = await capturer.CaptureAsync(_page, Environment, Plan, Request() with { Timeout = TimeSpan.FromMilliseconds(80) }, CancellationToken.None);

        Assert.IsFalse(stable);
        await _page.DidNotReceive().EvaluateAsync<bool>(PageCapturer.ProgressScript);
    }

    [TestMethod]
    public void Default_WaitsHalfASecondOfQuiet()
    {
        Assert.IsNotNull(PageCapturer.Default);
        StringAssert.Contains(PageCapturer.ProgressScript, "[role='progressbar'], [aria-busy='true']");
        StringAssert.Contains(PageCapturer.ProgressScript, "element.getBoundingClientRect().width > 0");
        StringAssert.StartsWith(PageCapturer.ProgressScript, "() => Array.from(document.querySelectorAll(");
        StringAssert.Contains(PageCapturer.ProgressScript, ".some((element) =>");
    }

    [TestMethod]
    public async Task Capture_Cancelled_StopsWaiting()
    {
        _page.EvaluateAsync<bool>(PageCapturer.ProgressScript).Returns(true);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        var capturer = new PageCapturer(TimeProvider.System, TimeSpan.Zero, TimeSpan.FromMilliseconds(5));

        await Assert.ThrowsAsync<OperationCanceledException>(() => capturer.CaptureAsync(_page, Environment, Plan, Request(), cancellation.Token));
    }

    private static PageCapturer Capturer() => new(TimeProvider.System, TimeSpan.Zero, TimeSpan.FromMilliseconds(1));

    private static CaptureRequest Request() => new()
    {
        Target = new CaptureTarget { Kind = TargetKind.Form, Table = "t" },
        Width = 1200,
        Height = 700,
        Timeout = TimeSpan.FromSeconds(20),
    };
}
