// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Hosting;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Writes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;

namespace D365Tools.OnPremises.Smoke;

/// <summary>
/// The screenshot tool (ADR 0060) against a live on-premises Dev organization, when <c>D365T_LIVE_BROWSER</c> is set:
/// a record form, a tab, a single control (with and without mask), a view with a masked column, the command bar and a
/// form in another language. Each image must be a PNG of the expected shape with more than a handful of colors;
/// masked values must come out black. The images and their metadata are saved below <c>D365T_LIVE_SCREENSHOTS</c>
/// (default: a temp folder). The test creates one record of <see cref="Table"/> and deletes it at the end; the user's
/// language is checked to be unchanged afterwards.
/// </summary>
[TestClass]
public sealed class McpScreenshotSmokeTests
{
    private const string Table = "dtm5_ribbontest";
    private const string Name = "dtm5_name";
    private const string SampleName = "Screenshot sample (test data)";

    private static DataverseConnection? _connection;
    private static ToolDispatcher _dispatcher = null!;
    private static SharedBrowser? _browser;
    private static Guid _record;
    private static string _root = null!;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task ConnectAsync(TestContext context)
    {
        var environment = new ProcessEnvironmentVariables();
        var url = environment.Read("D365T_LIVE_URL");
        var user = environment.Read("D365T_LIVE_USER");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(environment.Read("D365T_LIVE_PASSWORD"))
            || string.IsNullOrEmpty(environment.Read("D365T_LIVE_BROWSER")))
        {
            return;
        }

        var profile = new ConnectionProfile
        {
            Name = "live",
            EnvironmentUrl = new Uri(url),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = user, SecretReference = "env:D365T_LIVE_PASSWORD" },
        };
        var secrets = new SecretResolver([new EnvironmentSecretSource(environment)]);
        var factory = new DataverseConnectionFactory(new TokenProviderFactory([]), new ServiceClientBuilder(NullLogger.Instance), [new WindowsServiceConnector(secrets)]);
        _connection = await factory.ConnectAsync(profile, new ConnectionRequest(Write: true), context.CancellationToken);
        var sample = new Entity(Table) { [Name] = SampleName };
        _record = await _connection.Service.CreateAsync(sample, context.CancellationToken);

        _root = environment.Read("D365T_LIVE_SCREENSHOTS") is { Length: > 0 } folder ? folder : Directory.CreateTempSubdirectory("d365tools-screenshots-").FullName;
        var address = environment.Read("D365T_LIVE_HOST_ADDRESS") is { } text ? IPAddress.Parse(text) : null;
        var settings = new McpSettings
        {
            ProfileName = "live",
            Toolsets = new HashSet<Toolset> { Toolset.Screenshots, Toolset.Customizing },
            ResponseBudget = McpSettings.MaxResponseBudget,
            ProjectRoot = _root,
        };
        _browser = SharedBrowser.Create(profile, secrets, address, BrowserLimits.Default, environment);
        new DriverSetup(environment).InstallFirefox();
        _dispatcher = new ToolDispatcher(
            DataverseMcpServer.AllTools(screenshots: true),
            _connection,
            settings,
            MetadataSetup.Create(settings, profile, null, TimeProvider.System),
            new NullAuditSink(),
            NullLogger.Instance,
            TimeProvider.System,
            new WriteSession(settings, url, TimeProvider.System),
            new ScreenshotAccess(_browser, profile, settings, TimeProvider.System));
    }

    [ClassCleanup]
    public static async Task DisconnectAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.Service.DeleteAsync(Table, _record);
            _connection.Dispose();
        }
    }

    [TestInitialize]
    public void RequireEnvironment()
    {
        if (_connection is null)
        {
            Assert.Inconclusive("Set D365T_LIVE_URL, D365T_LIVE_USER, D365T_LIVE_PASSWORD and D365T_LIVE_BROWSER to run the screenshot smoke tests.");
        }
    }

    [TestMethod]
    public async Task Form_OfARecord_IsSavedWithMetadata()
    {
        var (result, image) = await CaptureAsync(new { target = "form", table = Table, id = _record, scope = "viewport", save = true, name = "smoke-form" });

        Assert.AreEqual(1600, image.Width);
        Assert.AreEqual(1000, image.Height);
        Assert.IsTrue(image.DistinctColors() > 20, "The form looks blank.");
        var metadata = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(_root, "docs", "screenshots", "smoke-form.json")))!;
        Assert.AreEqual("docs/screenshots/smoke-form.png", (string)result["saved"]!["image"]!);
        Assert.AreEqual(Table, (string)metadata["target"]!["table"]!);
        Assert.AreEqual("live", (string)metadata["environment"]!["profile"]!);
        Assert.IsFalse(metadata.ToJsonString().Contains("PASSWORD", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task Tab_OfTheMainForm_IsCroppedToThePanel()
    {
        var tab = await FirstTabAsync();
        var (_, image) = await CaptureAsync(new { target = "form", table = Table, id = _record, tab, save = true, name = "smoke-tab" });

        Assert.IsTrue(image.Width > 600 && image.Width <= 1600, "width " + image.Width);
        Assert.IsTrue(image.Height > 50 && image.Height < 900, "height " + image.Height);
        Assert.IsTrue(image.DistinctColors() > 10, "The tab looks blank.");
    }

    [TestMethod]
    public async Task Control_WithMask_IsPaintedBlack()
    {
        var (_, plain) = await CaptureAsync(new { target = "form", table = Table, id = _record, control = Name, save = true, name = "smoke-control" });
        var (masked, image) = await CaptureAsync(new { target = "form", table = Table, id = _record, control = Name, mask = new[] { Name }, save = true, name = "smoke-control-masked" });

        Assert.IsTrue(image.Height < 120 && image.Width > 400, image.Width + "x" + image.Height);
        Assert.IsTrue((int)masked["masked"]!["elements"]! >= 1, masked.ToJsonString());
        Assert.IsTrue(plain.BlackShare() < 0.05, "plain " + plain.BlackShare());
        Assert.IsTrue(image.BlackShare() > 0.3, "masked " + image.BlackShare());
    }

    [TestMethod]
    public async Task View_WithMaskedColumn_PaintsItsCells()
    {
        var (result, image) = await CaptureAsync(new { target = "view", table = Table, mask = new[] { Name }, scope = "viewport", save = true, name = "smoke-view" });

        Assert.AreEqual(1600, image.Width);
        Assert.IsTrue((int)result["masked"]!["elements"]! >= 1, result.ToJsonString());
        Assert.IsTrue(image.BlackShare() > 0.005, "black " + image.BlackShare());
        Assert.IsTrue(image.DistinctColors() > 20, "The view looks blank.");
    }

    [TestMethod]
    public async Task CommandBar_OfTheForm_IsAWideStrip()
    {
        var (_, image) = await CaptureAsync(new { target = "form", table = Table, id = _record, commandBar = true, save = true, name = "smoke-command-bar" });

        Assert.IsTrue(image.Width > image.Height * 4, image.Width + "x" + image.Height);
        Assert.IsTrue(image.Height < 80, "height " + image.Height);
        Assert.IsTrue(image.DistinctColors() > 10, "The command bar looks blank.");
    }

    [TestMethod]
    public async Task Dashboard_Default_IsRendered()
    {
        var (_, image) = await CaptureAsync(new { target = "dashboard", scope = "viewport", save = true, name = "smoke-dashboard" });

        Assert.AreEqual(1000, image.Height);
        Assert.IsTrue(image.DistinctColors() > 20, "The dashboard looks blank.");
    }

    [TestMethod]
    public async Task Form_InGerman_LeavesTheUserLanguageUnchanged()
    {
        var before = await LanguageAsync();
        var (result, image) = await CaptureAsync(new { target = "form", table = Table, id = _record, language = 1031, scope = "viewport", save = true, name = "smoke-form-1031" });

        Assert.AreEqual(1031, (int)result["language"]!);
        Assert.IsTrue(image.DistinctColors() > 20);
        Assert.AreEqual(before, await LanguageAsync());
    }

    private static async Task<int> LanguageAsync()
    {
        var user = ((Microsoft.Crm.Sdk.Messages.WhoAmIResponse)await _connection!.Service.ExecuteAsync(new Microsoft.Crm.Sdk.Messages.WhoAmIRequest())).UserId;
        var query = new QueryExpression("usersettings") { ColumnSet = new ColumnSet("uilanguageid") };
        query.Criteria.AddCondition("systemuserid", ConditionOperator.Equal, user);
        return (await _connection.Service.RetrieveMultipleAsync(query)).Entities.Single().GetAttributeValue<int>("uilanguageid");
    }

    private async Task<string> FirstTabAsync()
    {
        var forms = (await CallAsync("list_forms", new { table = Table, type = "main" }))["forms"]!.AsArray();
        var form = await CallAsync("describe_form", new { form = Guid.Parse((string)forms[0]!["id"]!) });
        return (string)form["tabs"]![0]!["name"]!;
    }

    private async Task<(JsonObject Result, PngPixels Image)> CaptureAsync(object arguments)
    {
        var result = await _dispatcher.CallAsync("capture_screenshot", Args(arguments), TestContext.CancellationToken);
        var json = JsonNode.Parse(((TextContentBlock)result.Content[0]).Text)!.AsObject();
        Assert.IsFalse(result.IsError == true, json.ToJsonString());
        var image = (ImageContentBlock)result.Content[1];
        Assert.AreEqual("image/png", image.MimeType);
        var saved = Path.Combine(_root, (string)json["saved"]!["image"]!);
        TestContext.WriteLine(saved + " " + json.ToJsonString());
        return (json, PngPixels.Decode(await File.ReadAllBytesAsync(saved)));
    }

    private async Task<JsonObject> CallAsync(string tool, object arguments)
    {
        var result = await _dispatcher.CallAsync(tool, Args(arguments), TestContext.CancellationToken);
        var json = JsonNode.Parse(((TextContentBlock)result.Content.Single()).Text)!.AsObject();
        Assert.IsFalse(result.IsError == true, json.ToJsonString());
        return json;
    }

    private static Dictionary<string, JsonElement> Args(object arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!;

    private sealed class NullAuditSink : IAuditSink
    {
        public void Write(AuditEntry entry)
        {
        }
    }
}
