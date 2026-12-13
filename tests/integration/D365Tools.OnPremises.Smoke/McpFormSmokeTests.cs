// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Writes;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;

namespace D365Tools.OnPremises.Smoke;

/// <summary>
/// The form tools of the MCP server (ADR 0056) against a live on-premises Dev organization: list and describe the
/// main form of <see cref="Table"/>, change it with update_form (token confirmation), and, when
/// <c>D365T_LIVE_BROWSER</c> is set, open the changed form in the Unified Interface and check that every control is
/// rendered in the section, column and row describe_form reports. Screenshots go to <c>D365T_LIVE_SCREENSHOTS</c>
/// (default: the temp folder). The original form definition is restored and published at the end.
/// </summary>
[TestClass]
public sealed class McpFormSmokeTests
{
    private const string SolutionName = "D365ToolsM5";
    private const string Table = "dtm5_ribbontest";

    // Rendered edges of controls in one column or row differ by less than this (borders, rounding).
    private const double Tolerance = 4;

    private static DataverseConnection? _connection;
    private static ToolDispatcher _dispatcher = null!;
    private static ProcessEnvironmentVariables _environment = null!;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [ClassInitialize]
    public static async Task ConnectAsync(TestContext context)
    {
        _environment = new ProcessEnvironmentVariables();
        var url = _environment.Read("D365T_LIVE_URL");
        var user = _environment.Read("D365T_LIVE_USER");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(_environment.Read("D365T_LIVE_PASSWORD")))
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
        var secrets = new SecretResolver([new EnvironmentSecretSource(_environment)]);
        var factory = new DataverseConnectionFactory(new TokenProviderFactory([]), new ServiceClientBuilder(NullLogger.Instance), [new WindowsServiceConnector(secrets)]);
        _connection = await factory.ConnectAsync(profile, new ConnectionRequest(Write: true), context.CancellationToken);
        var query = new QueryExpression("solution") { ColumnSet = new ColumnSet("uniquename"), TopCount = 1 };
        query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, SolutionName);
        if ((await _connection.Service.RetrieveMultipleAsync(query, context.CancellationToken)).Entities.Count != 1)
        {
            _connection = null;
            return;
        }

        var settings = new McpSettings
        {
            ProfileName = "live",
            AllowWrite = true,
            Toolsets = new HashSet<Toolset> { Toolset.Customizing },
            ResponseBudget = McpSettings.MaxResponseBudget,
        };
        _dispatcher = new ToolDispatcher(
            DataverseMcpServer.AllTools(),
            _connection,
            settings,
            MetadataSetup.Create(settings, profile, null, TimeProvider.System),
            new NullAuditSink(),
            NullLogger.Instance,
            TimeProvider.System,
            new WriteSession(settings, url, TimeProvider.System));
    }

    [ClassCleanup]
    public static void Disconnect() => _connection?.Dispose();

    [TestInitialize]
    public void RequireEnvironment()
    {
        if (_connection is null)
        {
            Assert.Inconclusive("Set D365T_LIVE_URL, D365T_LIVE_USER and D365T_LIVE_PASSWORD and create the throwaway solution named in this class.");
        }
    }

    [TestMethod]
    public async Task MainForm_ChangedByOperations_RendersWhereDescribeFormSays()
    {
        var list = await CallAsync("list_forms", new { table = Table, type = "main" });
        var forms = list["forms"]!.AsArray();
        Assert.AreEqual(1, forms.Count, list.ToJsonString());
        var formId = Guid.Parse((string)forms[0]!["id"]!);
        var original = (await _connection!.Service.RetrieveAsync("systemform", formId, new ColumnSet("formxml"), Token)).GetAttributeValue<string>("formxml");
        try
        {
            var before = await CallAsync("describe_form", new { form = formId });
            var tab = before["tabs"]![0]!;
            var section = (string)tab["sections"]![0]!["name"]!;
            var view = await DefaultViewAsync();
            var arguments = new { form = formId, solution = SolutionName, operations = Operations((string)tab["name"]!, section, view) };
            var preview = await CallAsync("update_form", arguments);
            Assert.IsTrue(preview["preview"]!["sections"]!.AsArray().Count >= 4, preview.ToJsonString());
            await ConfirmAsync("update_form", arguments, preview);

            var after = await CallAsync("describe_form", new { form = formId });
            Assert.AreEqual(0, after["problems"]!.AsArray().Count, after["problems"]!.ToJsonString());
            ExpectPositions(after, section);
            await File.WriteAllTextAsync(Path.Combine(Shots(), "m7-form-map.txt"), (string)after["map"]!, Token);
            if (!string.IsNullOrEmpty(_environment.Read("D365T_LIVE_BROWSER")))
            {
                await CheckRenderingAsync(after);
            }
        }
        finally
        {
            await _connection.Service.UpdateAsync(new Entity("systemform", formId) { ["formxml"] = original }, Token);
            await _connection.Service.ExecuteAsync(new PublishXmlRequest { ParameterXml = "<importexportxml><entities><entity>" + Table + "</entity></entities></importexportxml>" }, Token);
        }
    }

    // Covers anchored and positioned adds, a column count change, a table section (column span), a hidden cell, a new tab, a subgrid and a move.
    private static object[] Operations(string tab, string section, Guid view) =>
    [
        new { op = "updateSection", section, columns = 2 },
        new { op = "addField", column = "dtm5_code", after = "dtm5_name" },
        new { op = "addField", column = "dtm5_website", at = new { section, column = 2, row = 1 } },
        new { op = "addSpacer", before = "ownerid" },
        new { op = "addSection", name = "smoke_grid", tab, columns = 3, label = "Smoke grid" },
        new { op = "addField", column = "dtm5_count", at = new { section = "smoke_grid", column = 1 } },
        new { op = "addField", column = "dtm5_rate", at = new { section = "smoke_grid", column = 2 } },
        new { op = "addField", column = "dtm5_score", at = new { section = "smoke_grid", column = 3 } },
        new { op = "addField", column = "dtm5_amount", after = "dtm5_count" },
        new { op = "addField", column = "dtm5_notes", at = new { section = "smoke_grid", column = 1, row = 3 } },
        new { op = "setControl", control = "dtm5_notes", colSpan = 3 },
        new { op = "addField", column = "dtm5_due", after = "dtm5_rate" },
        new { op = "setControl", control = "dtm5_score", visible = false },
        new { op = "addTab", name = "smoke_tab", widths = new[] { 50, 50 }, label = "Smoke tab" },
        new { op = "addField", column = "dtm5_size", at = new { section = "smoke_tab_section_1" } },
        new { op = "addField", column = "dtm5_color", at = new { section = "smoke_tab_section_2" } },
        new { op = "addField", column = "dtm5_tags", after = "dtm5_size" },
        new { op = "addField", column = "dtm5_flag", before = "dtm5_color" },
        new { op = "setControl", control = "dtm5_flag", label = "Smoke flag", readOnly = true },
        new { op = "addSubgrid", id = "smoke_records", table = Table, view, at = new { section = "smoke_tab_section_2" } },
        new { op = "moveControl", control = "dtm5_website", after = "dtm5_count" },
    ];

    // The positions the operations aim at, in the coordinates describe_form reports.
    private static void ExpectPositions(JsonObject form, string section)
    {
        var positions = form["tabs"]!.AsArray()
            .SelectMany(tab => tab!["sections"]!.AsArray())
            .SelectMany(item => item!["cells"]!.AsArray().Select(cell => ((string)item["name"]!, cell!)))
            .ToDictionary(pair => (string)pair.Item2["control"]!, pair => pair.Item1 + " " + (pair.Item2["state"]?.GetValue<string>() ?? pair.Item2["column"] + "." + pair.Item2["row"]));
        var expected = new Dictionary<string, string>
        {
            ["dtm5_name"] = section + " 1.1",
            ["dtm5_code"] = section + " 1.2",
            ["ownerid"] = section + " 2.2",
            ["dtm5_count"] = "smoke_grid 1.1",
            ["dtm5_rate"] = "smoke_grid 2.1",
            ["dtm5_score"] = "smoke_grid hidden",
            ["dtm5_website"] = "smoke_grid 1.2",
            ["dtm5_due"] = "smoke_grid 2.3",
            ["dtm5_amount"] = "smoke_grid 1.3",
            ["dtm5_notes"] = "smoke_grid 1.4",
            ["dtm5_size"] = "smoke_tab_section_1 1.1",
            ["dtm5_tags"] = "smoke_tab_section_1 1.2",
            ["dtm5_flag"] = "smoke_tab_section_2 1.1",
            ["dtm5_color"] = "smoke_tab_section_2 1.2",
            ["smoke_records"] = "smoke_tab_section_2 1.3",
        };
        foreach (var (control, position) in expected)
        {
            Assert.AreEqual(position, positions.GetValueOrDefault(control), control + "\n" + (string)form["map"]!);
        }
    }

    private async Task CheckRenderingAsync(JsonObject form)
    {
        var url = _environment.Read("D365T_LIVE_URL")!.TrimEnd('/') + "/main.aspx?forceUCI=1&pagetype=entityrecord&etn=" + Table;
        await using var browser = await FormBrowser.OpenAsync(_environment.Read("D365T_LIVE_USER")!, _environment.Read("D365T_LIVE_PASSWORD")!, _environment.Read("D365T_LIVE_HOST_ADDRESS"));
        var tabs = form["tabs"]!.AsArray();
        await browser.GoAsync(url, "[data-id='tablist-" + (string)tabs[0]!["name"]! + "']");
        var report = new List<string>();
        foreach (var tab in tabs)
        {
            var name = (string)tab!["name"]!;
            await browser.SelectTabAsync(name);
            await browser.ScreenshotAsync(Path.Combine(Shots(), "m7-form-" + name + ".png"));
            await browser.SaveAsync(Path.Combine(Shots(), "m7-form-" + name + ".html"));
            foreach (var section in tab["sections"]!.AsArray())
            {
                report.AddRange(await CheckSectionAsync(browser, section!.AsObject()));
            }
        }

        await File.WriteAllLinesAsync(Path.Combine(Shots(), "m7-form-boxes.txt"), report, Token);
    }

    // Every shown control lies in its section; one column shares its left edge and grows downwards; columns go left to right; table rows share their top edge; hidden controls are not rendered.
    private static async Task<IEnumerable<string>> CheckSectionAsync(FormBrowser browser, JsonObject section)
    {
        var name = (string)section["name"]!;
        var box = await browser.BoxAsync("[data-id='" + name + "']") ?? throw new AssertFailedException("Section " + name + " is not rendered.");
        var cells = new List<(string Control, int Column, int Row, ElementBox Box)>();
        var report = new List<string> { name + " " + Describe(box) };
        foreach (var cell in section["cells"]!.AsArray().Select(cell => cell!.AsObject()))
        {
            var control = (string)cell["control"]!;
            var rendered = await browser.BoxAsync(
                "[data-id='" + control + "-FieldSectionItemContainer']", "[data-id='" + control + "']", "[data-control-name='" + control + "']", "[data-id='dataSetRoot_" + control + "']");
            report.Add("  " + control + " " + (cell["state"] ?? cell["column"] + "." + cell["row"]) + " " + (rendered is null ? "-" : Describe(rendered)));
            if (cell["state"] is not null)
            {
                Assert.IsNull(rendered, control + " is " + cell["state"] + " but rendered.");
                continue;
            }

            Assert.IsNotNull(rendered, control + " is not rendered.");
            Assert.IsTrue(rendered.Inside(box), control + " is outside section " + name + ".");
            cells.Add((control, (int)cell["column"]!, (int)cell["row"]!, rendered));
        }

        AssertGrid(name, (string)section["layout"]! == "table", cells);
        return report;
    }

    private static void AssertGrid(string section, bool table, List<(string Control, int Column, int Row, ElementBox Box)> cells)
    {
        foreach (var column in cells.GroupBy(cell => cell.Column))
        {
            var ordered = column.OrderBy(cell => cell.Row).ToList();
            Assert.IsTrue(ordered.All(cell => Math.Abs(cell.Box.X - ordered[0].Box.X) < Tolerance), section + " column " + column.Key + " is not aligned.");
            Assert.IsTrue(ordered.Zip(ordered.Skip(1)).All(pair => pair.Second.Box.Y > pair.First.Box.Y + Tolerance), section + " column " + column.Key + " is out of order.");
        }

        var lefts = cells.GroupBy(cell => cell.Column).OrderBy(group => group.Key).Select(group => group.Min(cell => cell.Box.X)).ToList();
        Assert.IsTrue(lefts.Zip(lefts.Skip(1)).All(pair => pair.Second > pair.First + Tolerance), section + " columns are out of order.");
        if (table)
        {
            foreach (var row in cells.GroupBy(cell => cell.Row))
            {
                Assert.IsTrue(row.All(cell => Math.Abs(cell.Box.Y - row.First().Box.Y) < Tolerance), section + " row " + row.Key + " is not aligned.");
            }
        }
    }

    private static string Describe(ElementBox box) => FormattableString.Invariant($"x={box.X:0} y={box.Y:0} w={box.Width:0} h={box.Height:0}");

    private static string Shots()
    {
        var folder = _environment.Read("D365T_LIVE_SCREENSHOTS") is { Length: > 0 } configured ? configured : Path.GetTempPath();
        Directory.CreateDirectory(folder);
        return folder;
    }

    private async Task<Guid> DefaultViewAsync()
    {
        var views = (await CallAsync("list_views", new { table = Table, queryType = "public" }))["views"]!.AsArray();
        return Guid.Parse((string)views.First(view => (bool)view!["isDefault"]!)!["id"]!);
    }

    private static Dictionary<string, JsonElement> Args(object arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!;

    private static JsonObject Json(CallToolResult result) => JsonNode.Parse(((TextContentBlock)result.Content.Single()).Text)!.AsObject();

    private static string? Error(CallToolResult result) => result.IsError == true ? (string?)Json(result)["error"]!["code"] : null;

    private async Task<JsonObject> CallAsync(string tool, object arguments)
    {
        var result = await _dispatcher.CallAsync(tool, Args(arguments), Token);
        Assert.IsNull(Error(result), Json(result).ToJsonString());
        return Json(result);
    }

    private async Task<JsonObject> ConfirmAsync(string tool, object arguments, JsonObject preview)
    {
        Assert.AreEqual("confirmationRequired", (string?)preview["status"], preview.ToJsonString());
        var withToken = Args(arguments);
        withToken[WriteTool.TokenArgument] = JsonSerializer.SerializeToElement(preview[WriteTool.TokenArgument]!.GetValue<string>());
        var result = await _dispatcher.CallAsync(tool, withToken, Token);
        Assert.IsNull(Error(result), Json(result).ToJsonString());
        Assert.AreEqual("executed", (string?)Json(result)["status"]);
        return Json(result);
    }

    private sealed class NullAuditSink : IAuditSink
    {
        public void Write(AuditEntry entry)
        {
        }
    }
}
