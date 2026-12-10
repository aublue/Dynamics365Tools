// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Tools;

[TestClass]
public sealed class DescribeTableToolTests
{
    private static async Task<(string Text, RecordingAuditSink Audit)> Call(string arguments, McpSettings? settings = null)
    {
        var audit = new RecordingAuditSink();
        var service = Fixtures.Service();
        var result = await Fixtures.Dispatcher(service, settings ?? Fixtures.AllToolsets(), audit).CallAsync("describe_table", Fixtures.Args(arguments), CancellationToken.None);
        Assert.AreEqual(0, service.ReceivedCalls().Count());
        return (Fixtures.Text(result), audit);
    }

    [TestMethod]
    public async Task Describe_ReturnsTheCompactSchema()
    {
        var (text, audit) = await Call("""{"table":"Account"}""");
        var json = JsonNode.Parse(text)!.AsObject();

        StringAssert.StartsWith(text, """{"table":"account","displayName":"Account","entitySet":"accounts","primaryId":"accountid","primaryName":"name","columns":[""");
        var columns = json["columns"]!.AsArray();
        Assert.AreEqual(18, columns.Count);
        Assert.AreEqual("""{"name":"accountid","type":"uniqueIdentifier","displayName":"Account","required":"systemRequired"}""", columns[0]!.ToJsonString());
        Assert.AreEqual("""{"name":"acme_priority","type":"picklist","displayName":"Priority","required":"recommended","optionSet":"acme_priority"}""", Column(json, "acme_priority"));
        Assert.AreEqual("""{"name":"createdon","type":"dateTime","displayName":"Created On","readOnly":true}""", Column(json, "createdon"));
        Assert.AreEqual("""{"name":"ownerid","type":"owner","displayName":"Owner","required":"systemRequired","targets":["team","systemuser"]}""", Column(json, "ownerid"));
        Assert.AreEqual("""{"name":"industrycode","type":"picklist","displayName":"Industry"}""", Column(json, "industrycode"));
        Assert.IsFalse(json.ContainsKey("keys"));
        Assert.IsFalse(json.ContainsKey("relationships"));
        Assert.IsFalse(json.ContainsKey("truncated"));
        var entry = audit.Entries.Single();
        Assert.AreEqual(("describe_table", "ok", "account", (int?)null, 0, false), (entry.Tool, entry.Outcome, entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    public async Task Describe_ColumnsFilterOptionsKeysAndRelationships()
    {
        var (text, _) = await Call("""{"table":"acme_project","columns":["acme_phase","ACME_PRIORITY"],"includeOptions":true,"includeRelationships":true}""");
        var json = JsonNode.Parse(text)!.AsObject();

        CollectionAssert.AreEqual(new[] { "acme_phase", "acme_priority" }, json["columns"]!.AsArray().Select(column => column!["name"]!.GetValue<string>()).ToArray());
        Assert.AreEqual("""[{"value":100000000,"label":"Planning"},{"value":100000001,"label":"In Progress"},{"value":100000002,"label":"1st Review"},{"value":100000003,"label":"Done"}]""", json["columns"]![0]!["options"]!.ToJsonString());
        Assert.AreEqual(3, json["columns"]![1]!["options"]!.AsArray().Count);
        Assert.AreEqual("""[{"name":"acme_projectnumber","columns":["acme_number"]},{"name":"acme_accountnumber","columns":["acme_accountid","acme_number"]}]""", json["keys"]!.ToJsonString());
        Assert.AreEqual("""{"name":"acme_project_parent_project","kind":"oneToMany","table":"acme_project","column":"acme_parentprojectid"}""", json["relationships"]![0]!.ToJsonString());
        Assert.AreEqual("""{"name":"acme_project_contact","kind":"manyToMany","table":"contact"}""", json["relationships"]![3]!.ToJsonString());
    }

    [TestMethod]
    public async Task Describe_LeavesOutDeniedColumns_AndRefusesThemInTheFilter()
    {
        var settings = Fixtures.AllToolsets() with { Access = new AccessPolicy([], [], ["account.revenue"]) };

        var (all, _) = await Call("""{"table":"account"}""", settings);
        var (denied, _) = await Call("""{"table":"account","columns":["revenue"]}""", settings);

        Assert.AreEqual(17, JsonNode.Parse(all)!["columns"]!.AsArray().Count);
        Assert.IsFalse(all.Contains("\"revenue\"", System.StringComparison.Ordinal));
        StringAssert.Contains(denied, "mcp.access.columnDenied");
    }

    [TestMethod]
    [DataRow("""{"table":"acount"}""", "mcp.metadata.tableUnknownSuggest")]
    [DataRow("""{"table":"email"}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","columns":["nmae"]}""", "mcp.metadata.columnUnknownSuggest")]
    [DataRow("""{"table":"account","columns":[]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","includeOptions":"yes"}""", "mcp.tool.argumentInvalid")]
    public async Task Describe_InvalidRequests_AreToolErrors(string arguments, string code)
    {
        var (text, _) = await Call(arguments);

        Assert.AreEqual(code, JsonNode.Parse(text)!["error"]!["code"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task Describe_OverBudget_DropsColumnsFromTheEnd()
    {
        const int budget = 1_000;

        var (text, audit) = await Call("""{"table":"acme_project","includeOptions":true}""", Fixtures.AllToolsets(budget));
        var json = JsonNode.Parse(text)!.AsObject();

        Assert.IsTrue(text.Length <= budget, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var kept = json["columns"]!.AsArray().Count;
        Assert.IsTrue(kept > 0);
        Assert.AreEqual(18 - kept, json["omittedColumns"]!.GetValue<int>());
        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
        Assert.IsTrue(audit.Entries.Single().Truncated);
        Assert.AreEqual("acme_accountid", json["columns"]![0]!["name"]!.GetValue<string>());
    }

    [TestMethod]
    [DataRow("account")]
    [DataRow("acme_project")]
    [DataRow("contact")]
    public async Task Describe_EveryFixtureTable_FitsTheDefaultBudgetWhole(string table)
    {
        var (text, _) = await Call($$"""{"table":"{{table}}","includeOptions":true,"includeRelationships":true}""");

        Assert.IsTrue(text.Length <= McpSettings.DefaultResponseBudget);
        Assert.IsFalse(text.Contains("\"truncated\"", System.StringComparison.Ordinal));
    }

    private static string Column(JsonObject json, string name) =>
        json["columns"]!.AsArray().Single(column => column!["name"]!.GetValue<string>() == name)!.ToJsonString();
}
