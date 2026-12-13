// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Screenshots;

[TestClass]
public sealed class CaptureScreenshotToolTests
{
    private const string Record = "11111111-2222-3333-4444-555555555555";
    private static readonly byte[] Full = [1, 2, 3, 4, 5];
    private static readonly byte[] Preview = [9, 8];

    private readonly IScreenshotBrowser _browser = Substitute.For<IScreenshotBrowser>();
    private readonly IOrganizationServiceAsync2 _service = Fixtures.Service();
    private readonly RecordingAuditSink _audit = new();
    private readonly ManualTime _time = new();
    private readonly List<CaptureRequest> _requests = [];
    private CaptureResult _result = new(Full, 1600, 1000, Preview, 800, 500, "main.aspx?x", Stable: true, MaskedElements: 2);

    [TestInitialize]
    public void Arrange()
    {
        _browser.CaptureAsync(Arg.Do<CaptureRequest>(_requests.Add), Arg.Any<CancellationToken>()).Returns(_ => _result);
    }

    [TestMethod]
    public void Descriptor_IsAReadToolOfTheScreenshotToolset()
    {
        var descriptor = new CaptureScreenshotTool().Descriptor;

        Assert.AreEqual("capture_screenshot", descriptor.Definition.Name);
        Assert.AreEqual(Toolset.Screenshots, descriptor.Toolset);
        Assert.IsFalse(descriptor.IsWrite);
    }

    [TestMethod]
    public async Task Capture_Form_ReturnsTheDescriptionAndThePreview()
    {
        var result = await Call($$"""{"target":"form","table":"Account","id":"{{Record}}","tab":"general"}""");

        Assert.IsNull(result.IsError);
        Assert.AreEqual(2, result.Content.Count);
        Assert.AreEqual(
            """{"url":"main.aspx?x","image":{"width":800,"height":500,"bytes":2},"stable":true,"fullSize":{"width":1600,"height":1000,"bytes":5}}""",
            ((TextContentBlock)result.Content[0]).Text);
        var image = (ImageContentBlock)result.Content[1];
        Assert.AreEqual("image/png", image.MimeType);
        CollectionAssert.AreEqual(Preview, Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(image.Data.ToArray())));
        var request = _requests.Single();
        Assert.AreEqual("account", request.Target.Table);
        Assert.AreEqual(Guid.Parse(Record), request.Target.RecordId);
        Assert.AreEqual("general", request.Target.Tab);
        Assert.AreEqual(0, request.Mask.Count);
        Assert.IsFalse(request.MaskTitle);
        var entry = _audit.Entries.Single();
        Assert.AreEqual(("capture_screenshot", "ok", "account"), (entry.Tool, entry.Outcome, entry.Table));
    }

    [TestMethod]
    public async Task Capture_DeniedColumns_AreMaskedWithTheTitle()
    {
        var settings = Settings() with { Access = new AccessPolicy([], [], ["account.revenue", "account.name"]) };

        var result = await Call("""{"target":"view","table":"account","mask":["telephone1","revenue"]}""", settings);

        var request = _requests.Single();
        CollectionAssert.AreEqual(new[] { "telephone1", "revenue", "name" }, request.Mask.ToArray());
        Assert.IsTrue(request.MaskTitle);
        Assert.AreEqual("""{"columns":["telephone1","revenue","name"],"elements":2}""", Json(result)["masked"]!.ToJsonString());
    }

    [TestMethod]
    public async Task Capture_MaskWithoutThePrimaryName_KeepsTheTitle()
    {
        await Call("""{"target":"form","table":"account","mask":["revenue"]}""");

        Assert.IsFalse(_requests.Single().MaskTitle);
    }

    [TestMethod]
    public async Task Capture_PageWithoutTable_ReadsNoMetadata()
    {
        _result = _result with { Preview = Full, PreviewWidth = 1600, PreviewHeight = 1000, Stable = false };

        var result = await Call("""{"target":"dashboard","mask":["name"],"language":1031}""");

        Assert.AreEqual(
            """{"url":"main.aspx?x","image":{"width":1600,"height":1000,"bytes":5},"stable":false,"masked":{"columns":["name"],"elements":2},"language":1031}""",
            Text(result));
        Assert.AreEqual(1031, _requests.Single().Language);
        Assert.IsNull(_audit.Entries.Single().Table);
    }

    [TestMethod]
    public async Task Capture_UnknownTable_StartsNoBrowser()
    {
        var result = await Call("""{"target":"form","table":"acount"}""");

        Assert.AreEqual("mcp.metadata.tableUnknownSuggest", Fixtures.ErrorCode(result));
        Assert.AreEqual(0, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_Production_IsBlockedUnlessAllowed()
    {
        var blocked = await Call("""{"target":"dashboard"}""", type: EnvironmentType.Prod);
        var allowed = await Call("""{"target":"dashboard"}""", Settings() with { AllowProductionScreenshots = true }, EnvironmentType.Prod);

        Assert.AreEqual(
            "Screenshots of the production profile dev need --allow-production-screenshots. (mcp.screenshot.productionBlocked)",
            Json(blocked)["error"]!["message"]!.GetValue<string>());
        Assert.IsNull(allowed.IsError);
        Assert.AreEqual(1, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_LanguageOutsideDev_IsRefused()
    {
        var test = await Call("""{"target":"dashboard","language":1031}""", profileType: EnvironmentType.Test);
        var plain = await Call("""{"target":"dashboard"}""", profileType: EnvironmentType.Test);

        Assert.AreEqual(
            "Screenshots in another language switch the user's interface language for the capture, which is allowed for Dev profiles only (profile dev). (mcp.screenshot.languageDevOnly)",
            Json(test)["error"]!["message"]!.GetValue<string>());
        Assert.IsNull(plain.IsError);
        Assert.AreEqual(1, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_RateLimit_IsPerSessionAndRetryable()
    {
        var access = Access(Settings() with { ScreenshotRateLimit = 1 });
        var dispatcher = Dispatcher(Settings(), access: access);

        await dispatcher.CallAsync("capture_screenshot", Fixtures.Args("""{"target":"dashboard"}"""), CancellationToken.None);
        var limited = await dispatcher.CallAsync("capture_screenshot", Fixtures.Args("""{"target":"dashboard"}"""), CancellationToken.None);

        Assert.AreEqual("mcp.screenshot.rateLimited", Fixtures.ErrorCode(limited));
        Assert.AreEqual(60, Json(limited)["error"]!["retryAfterSeconds"]!.GetValue<int>());
        StringAssert.Contains(Text(limited), "Too many screenshots; try again in 60 seconds.");
        Assert.AreEqual(1, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_SaveWithoutProjectRoot_IsRefused()
    {
        var result = await Call("""{"target":"dashboard","save":true}""");

        Assert.AreEqual(
            "Saving screenshots needs the project folder; start the server with --project-root. (mcp.screenshot.projectRootMissing)",
            Json(result)["error"]!["message"]!.GetValue<string>());
        Assert.AreEqual(0, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_InvalidName_IsRefused()
    {
        var result = await Call("""{"target":"dashboard","name":"../x"}""");

        Assert.AreEqual("mcp.tool.argumentInvalid", Fixtures.ErrorCode(result));
        Assert.AreEqual(0, _requests.Count);
    }

    [TestMethod]
    public async Task Capture_Save_WritesImageAndMetadata()
    {
        using var folder = new TempFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, ".git"));
        File.WriteAllText(Path.Combine(folder.Path, ".git", "HEAD"), "0123abcd\n");
        var queries = Fixtures.ReturnPages(_service, Fixtures.Page([Solution("acme_core", "1.2.0.0"), Solution("acme_ui", "1.0.0.3")]));
        var settings = Settings() with { ProjectRoot = folder.Path };
        _time.Advance(TimeSpan.FromSeconds(90.5));

        var result = await Call("""{"target":"form","table":"account","save":true,"solutions":["acme_core","acme_ui"],"width":1280,"height":720}""", settings);

        var name = "form-account-new-1280x720";
        Assert.AreEqual(
            $$"""{"image":"docs/screenshots/{{name}}.png","metadata":"docs/screenshots/{{name}}.json"}""",
            Json(result)["saved"]!.ToJsonString());
        CollectionAssert.AreEqual(Full, File.ReadAllBytes(Path.Combine(folder.Path, "docs", "screenshots", name + ".png")));
        var metadata = File.ReadAllText(Path.Combine(folder.Path, "docs", "screenshots", name + ".json"));
        StringAssert.EndsWith(metadata, "}\n");
        StringAssert.Contains(metadata, "\n  \"name\": \"" + name + "\",\n");
        Assert.AreEqual(
            """{"name":"form-account-new-1280x720","target":{"kind":"Form","table":"account"},"url":"main.aspx?x","environment":{"profile":"lab","type":"dev","host":"crm.example.invalid","organization":"orgdev"},"solutions":[{"uniqueName":"acme_core","version":"1.2.0.0"},{"uniqueName":"acme_ui","version":"1.0.0.3"}],"commit":"0123abcd","capturedAt":"2026-01-01T00:01:30Z","viewport":{"width":1280,"height":720},"scope":"Element","language":null,"image":{"width":1600,"height":1000},"masked":[],"stable":true}""",
            JsonNode.Parse(metadata)!.ToJsonString());
        var query = queries.Single();
        StringAssert.Contains(query, "<entity name=\"solution\">");
        StringAssert.Contains(query, "<condition attribute=\"uniquename\" operator=\"in\"><value>acme_core</value><value>acme_ui</value></condition>");
        StringAssert.Contains(query, "<order attribute=\"uniquename\" />");
        StringAssert.Contains(query, "<attribute name=\"uniquename\" />");
        StringAssert.Contains(query, "<attribute name=\"version\" />");
        StringAssert.Contains(query, "count=\"2\"");
    }

    [TestMethod]
    [DataRow("solution", "account.revenue", "mcp.access.tableDenied")]
    [DataRow("email", "solution.uniquename", "mcp.access.columnDenied")]
    [DataRow("email", "solution.version", "mcp.access.columnDenied")]
    public async Task Capture_SolutionsDenied_AreRefused(string table, string column, string code)
    {
        using var folder = new TempFolder();
        var settings = Settings() with { ProjectRoot = folder.Path, Access = new AccessPolicy([], [table], [column]) };

        var result = await Call("""{"target":"dashboard","save":true,"solutions":["acme_core"]}""", settings);

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, _requests.Count);
        Assert.AreEqual(0, _service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Capture_SaveWithName_UsesItAndNoSolutions()
    {
        using var folder = new TempFolder();

        var result = await Call("""{"target":"dashboard","save":true,"name":"overview"}""", Settings() with { ProjectRoot = folder.Path });

        Assert.AreEqual("docs/screenshots/overview.png", Json(result)["saved"]!["image"]!.GetValue<string>());
        var metadata = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Path, "docs", "screenshots", "overview.json")))!;
        Assert.IsNull(metadata["solutions"]);
        Assert.IsNull(metadata["commit"]);
        Assert.AreEqual(0, _service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Capture_SolutionsWithoutSave_AreNotRead()
    {
        var result = await Call("""{"target":"dashboard","solutions":["acme_core"]}""");

        Assert.IsNull(result.IsError);
        Assert.IsFalse(Json(result).ContainsKey("saved"));
        Assert.AreEqual(0, _service.ReceivedCalls().Count());
    }

    [TestMethod]
    public void Access_ValidatesAndBuildsTheStore()
    {
        var settings = Settings();
        var profile = Profile(EnvironmentType.Dev);

        Assert.IsNull(new ScreenshotAccess(_browser, profile, settings, _time).Store);
        Assert.IsNotNull(new ScreenshotAccess(_browser, profile, settings with { ProjectRoot = "." }, _time).Store);
        Assert.ThrowsExactly<ArgumentNullException>(() => new ScreenshotAccess(null!, profile, settings, _time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ScreenshotAccess(_browser, null!, settings, _time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ScreenshotAccess(_browser, profile, null!, _time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ScreenshotAccess(_browser, profile, settings, null!));
        var access = new ScreenshotAccess(_browser, profile, settings, _time);
        Assert.AreSame(_browser, access.Browser);
        Assert.AreSame(profile, access.Profile);
        Assert.AreSame(_time, access.Time);
    }

    [TestMethod]
    public void AllTools_HaveTheScreenshotToolOnlyWithABrowser()
    {
        Assert.IsFalse(DataverseMcpServer.AllTools().Any(tool => tool is CaptureScreenshotTool));
        Assert.AreEqual(1, DataverseMcpServer.AllTools(screenshots: true).Count(tool => tool is CaptureScreenshotTool));
        Assert.AreEqual(DataverseMcpServer.AllTools().Count() + 1, DataverseMcpServer.AllTools(screenshots: true).Count());
    }

    internal static ConnectionProfile Profile(EnvironmentType type) => new()
    {
        Name = "lab",
        EnvironmentUrl = new Uri("http://crm.example.invalid/orgdev/"),
        EnvironmentType = type,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = "DOM\\u", SecretReference = "env:PW" },
    };

    private static McpSettings Settings() => Fixtures.Settings() with { Toolsets = new HashSet<Toolset> { Toolset.Screenshots } };

    private static Entity Solution(string name, string version)
    {
        var solution = new Entity("solution", Guid.NewGuid());
        solution["uniquename"] = name;
        solution["version"] = version;
        return solution;
    }

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

    private static JsonObject Json(CallToolResult result) => JsonNode.Parse(Text(result))!.AsObject();

    private ScreenshotAccess Access(McpSettings settings, EnvironmentType profileType = EnvironmentType.Dev) =>
        new(_browser, Profile(profileType), settings, _time);

    private ToolDispatcher Dispatcher(McpSettings settings, EnvironmentType type = EnvironmentType.Dev, ScreenshotAccess? access = null) =>
        new(
            DataverseMcpServer.AllTools(screenshots: true),
            Fixtures.Connection(_service, type),
            settings,
            Fixtures.SnapshotMetadata(),
            _audit,
            NullLogger.Instance,
            TimeProvider.System,
            Fixtures.Writes(settings),
            access);

    private async Task<CallToolResult> Call(
        string arguments,
        McpSettings? settings = null,
        EnvironmentType type = EnvironmentType.Dev,
        EnvironmentType profileType = EnvironmentType.Dev)
    {
        var resolved = settings ?? Settings();
        var dispatcher = Dispatcher(resolved, type, Access(resolved, profileType));
        return await dispatcher.CallAsync("capture_screenshot", Fixtures.Args(arguments), CancellationToken.None);
    }
}

/// <summary>A folder that is deleted at the end of the test.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = Directory.CreateTempSubdirectory("d365tools-screenshots-").FullName;
    }

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
