// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Hosting;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Screenshots;

[TestClass]
public sealed class ScreenshotHostingTests
{
    private static readonly ConnectionProfile Profile = CaptureScreenshotToolTests.Profile(EnvironmentType.Dev) with { Name = "dev" };

    private static ProcessEnvironmentVariables Variables(params (string Name, string Value)[] values)
    {
        var map = values.ToDictionary(value => value.Name, value => value.Value);
        return new ProcessEnvironmentVariables(name => map.GetValueOrDefault(name));
    }

    private static McpSettings Parse(params string[] args) => SettingsParser.Parse(["--profile", "dev", .. args], Variables());

    private static string ErrorOf(params string[] args) => Assert.ThrowsExactly<D365Exception>(() => Parse(args)).ErrorCode;

    [TestMethod]
    public void Settings_Defaults()
    {
        var settings = Parse();

        Assert.IsNull(settings.ProjectRoot);
        Assert.AreEqual(800_000, settings.ScreenshotBudget);
        Assert.AreEqual(10, settings.ScreenshotRateLimit);
        Assert.IsFalse(settings.AllowProductionScreenshots);
        Assert.IsNull(settings.BrowserHostAddress);
        Assert.AreEqual(300, settings.BrowserIdleTimeout);
        Assert.AreEqual(1536, settings.BrowserMemoryLimit);
        Assert.AreEqual((800_000, 50_000, 5_000_000), (McpSettings.DefaultScreenshotBudget, McpSettings.MinScreenshotBudget, McpSettings.MaxScreenshotBudget));
        Assert.AreEqual((10, 120, 300, 1536), (McpSettings.DefaultScreenshotRateLimit, McpSettings.MaxScreenshotRateLimit, McpSettings.DefaultBrowserIdleTimeout, McpSettings.DefaultBrowserMemoryLimit));
        var plain = new McpSettings { ProfileName = "p" };
        Assert.AreEqual((800_000, 10, 300, 1536), (plain.ScreenshotBudget, plain.ScreenshotRateLimit, plain.BrowserIdleTimeout, plain.BrowserMemoryLimit));
    }

    [TestMethod]
    public void Settings_Options_AreRead()
    {
        var settings = Parse(
            "--toolsets", "screenshots", "--project-root", " /work/project ", "--screenshot-budget", "50000", "--screenshot-rate-limit", "120",
            "--allow-production-screenshots", "--browser-host-address", " 192.0.2.10 ", "--browser-idle-timeout", "30", "--browser-memory-limit", "256");

        CollectionAssert.AreEqual(new[] { Toolset.Screenshots }, settings.Toolsets.ToArray());
        Assert.AreEqual("/work/project", settings.ProjectRoot);
        Assert.AreEqual(50_000, settings.ScreenshotBudget);
        Assert.AreEqual(120, settings.ScreenshotRateLimit);
        Assert.IsTrue(settings.AllowProductionScreenshots);
        Assert.AreEqual(IPAddress.Parse("192.0.2.10"), settings.BrowserHostAddress);
        Assert.AreEqual(30, settings.BrowserIdleTimeout);
        Assert.AreEqual(256, settings.BrowserMemoryLimit);
    }

    [TestMethod]
    public void Settings_UpperBounds_AreAccepted()
    {
        var settings = Parse("--screenshot-budget", "5000000", "--screenshot-rate-limit", "1", "--browser-idle-timeout", "3600", "--browser-memory-limit", "16384");

        Assert.AreEqual((5_000_000, 1, 3600, 16_384), (settings.ScreenshotBudget, settings.ScreenshotRateLimit, settings.BrowserIdleTimeout, settings.BrowserMemoryLimit));
    }

    [TestMethod]
    public void Settings_Environment_IsRead()
    {
        var settings = SettingsParser.Parse([], Variables(
            ("DVT_MCP_PROFILE", "dev"),
            ("DVT_MCP_PROJECT_ROOT", "/p"),
            ("DVT_MCP_SCREENSHOT_BUDGET", "60000"),
            ("DVT_MCP_SCREENSHOT_RATE_LIMIT", "2"),
            ("DVT_MCP_ALLOW_PRODUCTION_SCREENSHOTS", "true"),
            ("DVT_MCP_BROWSER_HOST_ADDRESS", "::1"),
            ("DVT_MCP_BROWSER_IDLE_TIMEOUT", "60"),
            ("DVT_MCP_BROWSER_MEMORY_LIMIT", "512")));

        Assert.AreEqual(("/p", 60_000, 2, true), (settings.ProjectRoot, settings.ScreenshotBudget, settings.ScreenshotRateLimit, settings.AllowProductionScreenshots));
        Assert.AreEqual((IPAddress.IPv6Loopback, 60, 512), (settings.BrowserHostAddress, settings.BrowserIdleTimeout, settings.BrowserMemoryLimit));
    }

    [TestMethod]
    [DataRow("--project-root", " ")]
    [DataRow("--screenshot-budget", "49999")]
    [DataRow("--screenshot-budget", "5000001")]
    [DataRow("--screenshot-rate-limit", "0")]
    [DataRow("--screenshot-rate-limit", "121")]
    [DataRow("--browser-host-address", "crm.example.invalid")]
    [DataRow("--browser-idle-timeout", "29")]
    [DataRow("--browser-idle-timeout", "3601")]
    [DataRow("--browser-memory-limit", "255")]
    [DataRow("--browser-memory-limit", "16385")]
    public void Settings_InvalidValues_Throw(string option, string value)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Parse(option + "=" + value)).Error;

        Assert.AreEqual("mcp.settings.invalidValue", error.ErrorCode);
        Assert.IsTrue(error.Arguments.TryGetValue("option", out var name));
        Assert.AreEqual(option, name);
    }

    [TestMethod]
    public void Settings_Toolset_IsCaseInsensitive() =>
        CollectionAssert.AreEqual(new[] { Toolset.Screenshots }, Parse("--toolsets", "Screenshots").Toolsets.ToArray());

    [TestMethod]
    public void Limits_AreSecondsAndMegabytes()
    {
        var limits = DefaultServices.Limits(new McpSettings { ProfileName = "p", BrowserIdleTimeout = 45, BrowserMemoryLimit = 300 });

        Assert.AreEqual(TimeSpan.FromSeconds(45), limits.IdleTimeout);
        Assert.AreEqual(300L * 1024 * 1024, limits.MemoryLimit);
        Assert.AreEqual(16_384L * 1024 * 1024, DefaultServices.Limits(new McpSettings { ProfileName = "p", BrowserMemoryLimit = 16_384 }).MemoryLimit);
    }

    [TestMethod]
    public void RateLimiter_WithOwnKey_ReportsIt()
    {
        var limiter = new WriteRateLimiter(1, new ManualTime(), McpErrorKeys.ScreenshotRateLimited);
        limiter.Acquire();

        Assert.AreEqual("mcp.screenshot.rateLimited", Assert.ThrowsExactly<D365Exception>(limiter.Acquire).ErrorCode);
        Assert.AreEqual("mcp.write.rateLimited", Assert.ThrowsExactly<D365Exception>(() =>
        {
            var plain = new WriteRateLimiter(1, new ManualTime());
            plain.Acquire();
            plain.Acquire();
        }).ErrorCode);
    }

    [TestMethod]
    public void EnglishMessages_KnowTheBrowserTexts()
    {
        var text = EnglishMessages.Default.Format(new D365Error(BrowserErrorKeys.NotInstalled, new TranslationArgument("command", "x")));

        Assert.AreEqual("Firefox for screenshots is not installed; run x once. (browser.firefox.notInstalled)", text);
    }

    [TestMethod]
    [DataRow(new[] { "browser", "install" }, true)]
    [DataRow(new[] { "browser" }, false)]
    [DataRow(new[] { "install", "browser" }, false)]
    [DataRow(new[] { "browser", "install", "x" }, false)]
    [DataRow(new[] { "--profile", "dev" }, false)]
    public void BrowserCommand_MatchesOnlyTheInstallCommand(string[] args, bool expected) =>
        Assert.AreEqual(expected, BrowserCommand.Matches(args));

    [TestMethod]
    public void BrowserCommand_Install_RunsTheDriver()
    {
        var calls = new List<string[]>();
        using var error = new StringWriter();
        var setup = new DriverSetup(Variables(("DVT_BROWSER_NODE", "/n")), (_, _) => { }, _ => true, args =>
        {
            calls.Add(args);
            return 0;
        });

        Assert.AreEqual(McpHost.ExitOk, BrowserCommand.Install(setup, error));
        CollectionAssert.AreEqual(new[] { "install", "firefox" }, calls.Single());
        Assert.AreEqual(string.Empty, error.ToString());
    }

    [TestMethod]
    public void BrowserCommand_FailedInstall_WritesTheMessage()
    {
        using var error = new StringWriter();
        var setup = new DriverSetup(Variables(("DVT_BROWSER_NODE", "/n")), (_, _) => { }, _ => true, _ => 2);

        Assert.AreEqual(McpHost.ExitStartupFailed, BrowserCommand.Install(setup, error));
        Assert.AreEqual("Installing Firefox for screenshots failed (exit code 2). (browser.firefox.installFailed)" + Environment.NewLine, error.ToString());
        Assert.ThrowsExactly<ArgumentNullException>(() => BrowserCommand.Install(null!, error));
        Assert.ThrowsExactly<ArgumentNullException>(() => BrowserCommand.Install(setup, null!));
    }

    [TestMethod]
    public async Task RunStdio_BrowserInstall_DoesNotStartTheServer()
    {
        using var error = new StringWriter();
        var output = new MemoryStream();

        var exit = await McpHost.RunStdioAsync(["browser", "install"], Variables(("PATH", "/nonexistent-d365tools")), error, new MemoryStream(), output, CancellationToken.None);

        Assert.AreEqual(McpHost.ExitStartupFailed, exit);
        Assert.AreEqual(
            "Node.js was not found for the browser driver; install Node.js or set DVT_BROWSER_NODE to its executable. (browser.driver.nodeMissing)" + Environment.NewLine,
            error.ToString());
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public async Task Host_WithScreenshotToolset_OffersTheToolAndDisposesTheBrowser()
    {
        var browser = Substitute.For<IScreenshotBrowser>();
        browser.CaptureAsync(Arg.Any<CaptureRequest>(), Arg.Any<CancellationToken>())
            .Returns(new CaptureResult([1, 2], 10, 10, [7], 5, 5, "main.aspx", Stable: true, MaskedElements: 0));
        var created = new List<(ConnectionProfile Profile, McpSettings Settings)>();
        var host = Host((profile, settings) =>
        {
            created.Add((profile, settings));
            return browser;
        });
        var toServer = new Pipe();
        var toClient = new Pipe();

        var run = host.RunAsync(["--profile", "dev", "--toolsets", "screenshots"], Variables(), toServer.Reader.AsStream(), toClient.Writer.AsStream(), CancellationToken.None);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())))
        {
            var tools = await client.ListToolsAsync();
            CollectionAssert.AreEqual(new[] { "capture_screenshot" }, tools.Select(tool => tool.Name).ToArray());

            var result = await client.CallToolAsync("capture_screenshot", new Dictionary<string, object?> { ["target"] = "dashboard" });

            Assert.IsNull(result.IsError);
            Assert.AreEqual("image/png", ((ImageContentBlock)result.Content[1]).MimeType);
        }

        await toServer.Writer.CompleteAsync();
        Assert.AreEqual(McpHost.ExitOk, await run.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.AreSame(Profile, created.Single().Profile);
        CollectionAssert.AreEqual(new[] { Toolset.Screenshots }, created.Single().Settings.Toolsets.ToArray());
        await browser.Received(1).DisposeAsync();
    }

    [TestMethod]
    public async Task Host_WithoutScreenshotToolset_CreatesNoBrowser()
    {
        var created = 0;
        var host = Host((_, _) =>
        {
            created++;
            return Substitute.For<IScreenshotBrowser>();
        });

        var exit = await host.RunAsync(["--profile", "dev", "--toolsets", "data"], Variables(), new MemoryStream(), new MemoryStream(), CancellationToken.None);

        Assert.AreEqual(McpHost.ExitOk, exit);
        Assert.AreEqual(0, created);
    }

    [TestMethod]
    public async Task Host_WithoutBrowserFactory_LeavesTheToolOut()
    {
        var host = Host(null);
        var toServer = new Pipe();
        var toClient = new Pipe();

        var run = host.RunAsync(["--profile", "dev", "--toolsets", "screenshots,data"], Variables(), toServer.Reader.AsStream(), toClient.Writer.AsStream(), CancellationToken.None);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())))
        {
            var tools = await client.ListToolsAsync();
            Assert.IsFalse(tools.Any(tool => tool.Name == "capture_screenshot"));
        }

        await toServer.Writer.CompleteAsync();
        Assert.AreEqual(McpHost.ExitOk, await run.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    private static McpHost Host(Func<ConnectionProfile, McpSettings, IScreenshotBrowser>? browsers)
    {
        var profiles = Substitute.For<IConnectionProfileStore>();
        profiles.GetAsync("dev", Arg.Any<CancellationToken>()).Returns(Profile);
        var connections = Substitute.For<IDataverseConnectionFactory>();
        connections.ConnectAsync(Profile, Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Fixtures.Connection(Fixtures.Service()));
        var error = new StringWriter();
        return new McpHost(profiles, connections, new TextWriterLoggerFactory(error, LogLevel.Warning), new JsonLineAuditSink(error), error, browsers: browsers);
    }
}
