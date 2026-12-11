// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
/// The view tools of the MCP server (ADR 0055) against a live on-premises Dev organization, through the tool
/// dispatcher with the token confirmation flow. They need the throwaway unmanaged solution <see cref="SolutionName"/>
/// with the user-owned table <see cref="Table"/> and its generated system views; they are inconclusive otherwise.
/// The test creates, changes, copies and deletes its own views and restores the default view.
/// </summary>
[TestClass]
public sealed class McpViewSmokeTests
{
    private const string SolutionName = "D365ToolsM5";
    private const string Table = "dtm5_ribbontest";
    private const string Name = "Smoke view";

    private static DataverseConnection? _connection;
    private static ToolDispatcher _dispatcher = null!;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [ClassInitialize]
    public static async Task ConnectAsync(TestContext context)
    {
        var environment = new ProcessEnvironmentVariables();
        var url = environment.Read("D365T_LIVE_URL");
        var user = environment.Read("D365T_LIVE_USER");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(environment.Read("D365T_LIVE_PASSWORD")))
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
    public async Task Views_CreateEditDefaultCopyDelete_ThenRestore()
    {
        var views = (await CallAsync("list_views", new { table = Table }))["views"]!.AsArray();
        var original = views.Single(view => (int)view!["queryType"]! == 0 && (bool)view["isDefault"]!)!;
        var originalId = (string)original["id"]!;
        var described = await CallAsync("describe_view", new { view = originalId });
        Assert.AreEqual("dtm5_ribbontestid", (string?)described["layout"]!["rowId"]);
        Assert.IsTrue(described["columns"]!.AsArray().Any(column => (string?)column!["name"] == "dtm5_name"));
        var created = new List<Guid>();
        try
        {
            var id = await CreateAsync(created);
            await EditAsync(id);
            await DefaultAsync(id, originalId);
            await CopyAsync(id, created);
            await RefusalsAsync(views);
        }
        finally
        {
            await RestoreAsync(originalId, created);
        }

        var after = (await CallAsync("list_views", new { table = Table }))["views"]!.AsArray();
        Assert.AreEqual(views.Count, after.Count);
        Assert.IsTrue(after.Single(view => (string?)view!["id"] == originalId)!["isDefault"]!.GetValue<bool>());
    }

    private async Task<Guid> CreateAsync(List<Guid> created)
    {
        var arguments = new
        {
            table = Table,
            solution = SolutionName,
            name = new Dictionary<string, string> { ["1033"] = Name, ["1031"] = "Smoke-Ansicht" },
            description = "Created by the smoke test.",
            columns = new object[] { new { name = "dtm5_name", width = 200 }, new { name = "createdon", width = 100 }, new { name = "own.fullname", width = 150 } },
            links = new[]
            {
                new { alias = "own", table = "systemuser", from = "systemuserid", to = "ownerid", linkType = "outer", filter = new { conditions = new[] { new { column = "isdisabled", @operator = "eq", value = (object)false } } } },
            },
            sort = new[] { new { column = "createdon", descending = true } },
            filter = new { type = "and", conditions = new object[] { new { column = "statecode", @operator = "eq", value = 0 }, new { column = "own.fullname", @operator = "not-null" } } },
        };
        var preview = await CallAsync("create_view", arguments);
        Assert.AreEqual(3, preview["preview"]!["view"]!["columns"]!.AsArray().Count);
        var result = await ConfirmAsync("create_view", arguments, preview);
        var id = Guid.Parse((string)result["id"]!);
        created.Add(id);
        StringAssert.Contains((string?)result["nextStep"], "dvt solution export");

        var view = await CallAsync("describe_view", new { view = id });
        Assert.AreEqual("Smoke-Ansicht", (string?)view["labels"]!["name"]!["1031"]);
        Assert.AreEqual("own", (string?)view["links"]![0]!["alias"]);
        Assert.AreEqual("isdisabled", (string?)view["links"]![0]!["filter"]!["conditions"]![0]!["column"]);
        CollectionAssert.AreEqual(new[] { "dtm5_name", "createdon", "own.fullname" }, view["columns"]!.AsArray().Select(column => (string?)column!["name"]).ToArray());
        Assert.IsTrue((bool)view["sort"]![0]!["descending"]!);
        Assert.IsTrue(await InSolutionAsync(id));
        return id;
    }

    private async Task EditAsync(Guid id)
    {
        var change = new
        {
            view = id,
            solution = SolutionName,
            name = "Smoke view (changed)",
            columns = new object[] { new { name = "own.fullname", width = 120 }, new { name = "dtm5_name", width = 250 } },
            sort = new[] { new { column = "dtm5_name", descending = false } },
            filter = new { type = "or", conditions = new object[] { new { column = "dtm5_name", @operator = "like", value = "a%" }, new { column = "createdon", @operator = "last-x-days", value = 30 } } },
        };
        var preview = await CallAsync("update_view", change);
        var changes = preview["preview"]!["changes"]!.AsObject();
        CollectionAssert.IsSubsetOf(new[] { "columns", "sort", "filter", "name" }, changes.Select(pair => pair.Key).ToArray());
        await ConfirmAsync("update_view", change, preview);
        var view = await CallAsync("describe_view", new { view = id });
        Assert.AreEqual("Smoke view (changed)", (string?)view["name"]);
        Assert.AreEqual(250, (int)view["columns"]![1]!["width"]!);
        Assert.AreEqual("or", (string?)view["filter"]!["type"]);
        Assert.IsFalse(((string)view["fetchXml"]!).Contains("createdon\" />", StringComparison.Ordinal));

        var notFetched = await CallRawAsync("update_view", new { view = id, solution = SolutionName, layoutXml = ((string)view["layoutXml"]!).Replace("dtm5_name\"", "modifiedon\"", StringComparison.Ordinal) });
        Assert.AreEqual("customizing.view.columnNotFetched", Error(notFetched));
        var notForGrid = await CallRawAsync("update_view", new { view = id, solution = SolutionName, columns = new[] { "owneridname" } });
        Assert.AreEqual("customizing.view.columnNotForGrid", Error(notForGrid));
        var unknown = await CallRawAsync("update_view", new { view = id, solution = SolutionName, columns = new[] { "dtm5_nope" } });
        Assert.AreEqual("customizing.view.columnUnknown", Error(unknown));
    }

    private async Task DefaultAsync(Guid id, string originalId)
    {
        var arguments = new { view = id, solution = SolutionName };
        var preview = await CallAsync("set_default_view", arguments);
        Assert.AreEqual(originalId, (string?)preview["preview"]!["previousDefault"]![0]!["id"]);
        await ConfirmAsync("set_default_view", arguments, preview);
        var defaults = (await CallAsync("list_views", new { table = Table, queryType = "public" }))["views"]!.AsArray().Where(view => (bool)view!["isDefault"]!).ToList();
        Assert.AreEqual(id.ToString(), (string?)defaults.Single()!["id"]);
        Assert.AreEqual("mcp.customizing.view.isDefault", Error(await CallRawAsync("delete_view", new { view = id })));

        var back = new { view = Guid.Parse(originalId), solution = SolutionName };
        await ConfirmAsync("set_default_view", back, await CallAsync("set_default_view", back));
    }

    private async Task CopyAsync(Guid id, List<Guid> created)
    {
        var arguments = new { table = Table, solution = SolutionName, name = "Smoke copy", copyFrom = id, sort = new[] { new { column = "createdon", descending = true } } };
        var result = await ConfirmAsync("create_view", arguments, await CallAsync("create_view", arguments));
        var copy = Guid.Parse((string)result["id"]!);
        created.Add(copy);
        var view = await CallAsync("describe_view", new { view = copy });
        Assert.AreEqual(2, view["columns"]!.AsArray().Count);
        Assert.AreEqual("createdon", (string?)view["sort"]![0]!["column"]);

        foreach (var target in created.ToList())
        {
            await ConfirmAsync("delete_view", new { view = target }, await CallAsync("delete_view", new { view = target }));
            created.Remove(target);
        }
    }

    private async Task RefusalsAsync(JsonArray views)
    {
        var inactive = views.Single(view => (int)view!["queryType"]! == 0 && !(bool)view["isDefault"]! && !(bool)view["canBeDeleted"]!)!;
        Assert.AreEqual("mcp.customizing.view.systemRequired", Error(await CallRawAsync("delete_view", new { view = (string)inactive["id"]! })));
        var quickFind = views.Single(view => (string?)view!["queryTypeName"] == "quickFind")!;
        Assert.AreEqual("mcp.customizing.view.notPublic", Error(await CallRawAsync("delete_view", new { view = (string)quickFind["id"]! })));
        var noSearch = await CallRawAsync("update_view", new { view = (string)quickFind["id"]!, solution = SolutionName, filter = new { conditions = new[] { new { column = "statecode", @operator = "eq", value = 0 } } } });
        Assert.AreEqual("customizing.view.quickFindMissing", Error(noSearch));
    }

    private async Task RestoreAsync(string originalId, List<Guid> created)
    {
        var service = _connection!.Service;
        foreach (var id in created)
        {
            await service.UpdateAsync(new Entity("savedquery", id) { ["isdefault"] = false }, Token);
            await service.DeleteAsync("savedquery", id, Token);
        }

        var original = await service.RetrieveAsync("savedquery", Guid.Parse(originalId), new ColumnSet("isdefault"), Token);
        if (!original.GetAttributeValue<bool>("isdefault"))
        {
            await service.UpdateAsync(new Entity("savedquery", original.Id) { ["isdefault"] = true }, Token);
        }
    }

    // The table may be in the solution with all its subcomponents; then the view comes with it. Either way it must be in the export.
    private async Task<bool> InSolutionAsync(Guid id)
    {
        var export = (ExportSolutionResponse)await _connection!.Service.ExecuteAsync(new ExportSolutionRequest { SolutionName = SolutionName, Managed = false }, Token);
        using var archive = new ZipArchive(new MemoryStream(export.ExportSolutionFile), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry("customizations.xml")!.Open());
        return (await reader.ReadToEndAsync(Token)).Contains(id.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, JsonElement> Args(object arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!;

    private static JsonObject Json(CallToolResult result) => JsonNode.Parse(((TextContentBlock)result.Content.Single()).Text)!.AsObject();

    private static string? Error(CallToolResult result) => result.IsError == true ? (string?)Json(result)["error"]!["code"] : null;

    private async Task<CallToolResult> CallRawAsync(string tool, object arguments) => await _dispatcher.CallAsync(tool, Args(arguments), Token);

    private async Task<JsonObject> CallAsync(string tool, object arguments)
    {
        var result = await CallRawAsync(tool, arguments);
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
