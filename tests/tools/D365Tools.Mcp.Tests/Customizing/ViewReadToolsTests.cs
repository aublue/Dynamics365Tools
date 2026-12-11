// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata.Query;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class ViewReadToolsTests
{
    [TestMethod]
    public async Task ListViews_QueriesByTypeCode_AndSummarizes()
    {
        var harness = new ViewHarness();
        harness.Listed.Add(harness.Views[ViewHarness.Active]);
        var bare = new Entity("savedquery") { ["savedqueryid"] = ViewHarness.Custom, ["statecode"] = new OptionSetValue(1) };
        harness.Listed.Add(bare);

        var result = Fixtures.Json(await harness.Call("list_views", "{\"table\":\"account\",\"queryType\":\"public\"}"));

        Assert.AreEqual(
            "{\"table\":\"account\",\"views\":["
            + "{\"id\":\"00000000-0000-0000-0000-00000000000a\",\"name\":\"Active Accounts\",\"queryType\":0,\"queryTypeName\":\"public\",\"isDefault\":true,\"isQuickFind\":false,\"state\":\"active\",\"managed\":false,\"customizable\":true,\"canBeDeleted\":false},"
            + "{\"id\":\"00000000-0000-0000-0000-00000000000c\",\"name\":\"\",\"queryType\":0,\"queryTypeName\":\"public\",\"isDefault\":false,\"isQuickFind\":false,\"state\":\"inactive\",\"managed\":false,\"customizable\":true,\"canBeDeleted\":true}]}",
            result.ToJsonString());
        Assert.IsFalse(harness.Audit.Entries.Single().Truncated);
        var query = harness.Queries.Single();
        Assert.AreEqual("savedquery", query.EntityName);
        CollectionAssert.AreEqual(
            new[] { "savedqueryid", "name", "returnedtypecode", "querytype", "isdefault", "isquickfindquery", "statecode", "ismanaged", "iscustomizable", "canbedeleted" },
            query.ColumnSet.Columns.ToArray());
        CollectionAssert.AreEqual(new[] { "returnedtypecode=1", "querytype=0" }, query.Criteria.Conditions.Select(condition => condition.AttributeName + "=" + condition.Values.Single()).ToArray());
        Assert.IsTrue(query.Criteria.Conditions.All(condition => condition.Operator == ConditionOperator.Equal));
        CollectionAssert.AreEqual(new[] { "querytype Ascending", "name Ascending" }, query.Orders.Select(order => order.AttributeName + " " + order.OrderType).ToArray());
        var metadata = harness.Single<RetrieveMetadataChangesRequest>().Query;
        CollectionAssert.AreEqual(new[] { "LogicalName", "ObjectTypeCode" }, metadata.Properties.PropertyNames.ToArray());
        var condition = metadata.Criteria.Conditions.Single();
        Assert.AreEqual(("LogicalName", MetadataConditionOperator.Equals, "account"), (condition.PropertyName, condition.ConditionOperator, (string)condition.Value));
    }

    [TestMethod]
    public async Task ListViews_AllTypes_WithoutTypeFilter()
    {
        var harness = new ViewHarness();

        var result = Fixtures.Json(await harness.Call("list_views", "{\"table\":\"ACCOUNT\"}"));

        Assert.AreEqual(0, result["views"]!.AsArray().Count);
        Assert.AreEqual(1, harness.Queries.Single().Criteria.Conditions.Count);
        Assert.AreEqual("account", (string)harness.Single<RetrieveMetadataChangesRequest>().Query.Criteria.Conditions.Single().Value);
    }

    [TestMethod]
    public async Task ListViews_UnknownQueryType_IsInvalid()
    {
        var harness = new ViewHarness();

        Assert.AreEqual("mcp.tool.argumentInvalid", Fixtures.ErrorCode(await harness.Call("list_views", "{\"table\":\"account\",\"queryType\":\"weird\"}")));
    }

    [TestMethod]
    public async Task ListViews_TableWithoutTypeCode_IsUnknown()
    {
        var harness = new ViewHarness();
        harness.Metadata.Clear();

        Assert.AreEqual("customizing.view.tableUnknown", Fixtures.ErrorCode(await harness.Call("list_views", "{\"table\":\"account\"}")));
    }

    [TestMethod]
    public async Task ListViews_CutsToTheBudget()
    {
        var harness = new ViewHarness(budget: McpSettings.MinResponseBudget);
        harness.Listed.AddRange(Enumerable.Repeat(harness.Views[ViewHarness.Active], 20));

        var result = Fixtures.Json(await harness.Call("list_views", "{\"table\":\"account\"}"));

        Assert.IsTrue(result["truncated"]!.GetValue<bool>());
        Assert.IsTrue(harness.Audit.Entries.Single().Truncated);
        Assert.IsTrue(result["views"]!.AsArray().Count is > 0 and < 20);
    }

    [TestMethod]
    public async Task DescribeView_ReturnsModelLabelsAndXml()
    {
        var harness = new ViewHarness();
        harness.Labels[(ViewHarness.Active, "name")] = ViewHarness.Label(("Active Accounts", 1033), ("Aktive Firmen", 1031));
        harness.Views[ViewHarness.Active]["fetchxml"] = ViewHarness.Fetch.Replace(
            "</filter></entity>",
            "<condition attribute=\"name\" operator=\"in\"><value>a</value></condition><condition attribute=\"name\" operator=\"between\"><value>a</value><value>b</value></condition>"
            + "<condition attribute=\"createdon\" operator=\"today\" /></filter><link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"own\">"
            + "<filter><filter type=\"or\" /></filter><link-entity name=\"businessunit\" from=\"businessunitid\" to=\"businessunitid\" alias=\"bu\" /></link-entity></entity>",
            System.StringComparison.Ordinal);

        var result = Fixtures.Json(await harness.Call("describe_view", "{\"view\":\"00000000-0000-0000-0000-00000000000a\"}"));

        Assert.AreEqual("account", (string?)result["table"]);
        Assert.AreEqual("Active Accounts description", (string?)result["description"]);
        Assert.AreEqual("{\"name\":{\"1031\":\"Aktive Firmen\",\"1033\":\"Active Accounts\"},\"description\":{}}", result["labels"]!.ToJsonString());
        Assert.AreEqual("{\"object\":\"1\",\"jump\":\"name\",\"rowId\":\"accountid\"}", result["layout"]!.ToJsonString());
        Assert.AreEqual("[{\"name\":\"name\",\"width\":300},{\"name\":\"createdon\",\"width\":125}]", result["columns"]!.ToJsonString());
        Assert.AreEqual("[{\"column\":\"name\",\"descending\":false}]", result["sort"]!.ToJsonString());
        Assert.AreEqual(
            "{\"type\":\"and\",\"conditions\":[{\"column\":\"statecode\",\"operator\":\"eq\",\"value\":\"0\"},{\"column\":\"name\",\"operator\":\"in\",\"values\":[\"a\"]},"
            + "{\"column\":\"name\",\"operator\":\"between\",\"values\":[\"a\",\"b\"]},{\"column\":\"createdon\",\"operator\":\"today\"}]}",
            result["filter"]!.ToJsonString());
        Assert.AreEqual(
            "[{\"alias\":\"own\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"ownerid\",\"linkType\":\"inner\",\"filter\":{\"type\":\"and\",\"conditions\":[],\"filters\":[{\"type\":\"or\",\"conditions\":[]}]},"
            + "\"links\":[{\"alias\":\"bu\",\"table\":\"businessunit\",\"from\":\"businessunitid\",\"to\":\"businessunitid\",\"linkType\":\"inner\"}]}]",
            result["links"]!.ToJsonString());
        Assert.AreEqual(ViewHarness.Layout, (string?)result["layoutXml"]);
        StringAssert.StartsWith((string?)result["fetchXml"], "<fetch version=\"1.0\"", System.StringComparison.Ordinal);
        var labels = harness.Requests.OfType<RetrieveLocLabelsRequest>().ToList();
        CollectionAssert.AreEqual(new[] { "name", "description" }, labels.Select(request => request.AttributeName).ToArray());
        Assert.IsTrue(labels.All(request => request.IncludeUnpublished && request.EntityMoniker.LogicalName == "savedquery" && request.EntityMoniker.Id == ViewHarness.Active));
        CollectionAssert.Contains(harness.Columns.Single().Columns.ToArray(), "fetchxml");
        CollectionAssert.Contains(harness.Columns.Single().Columns.ToArray(), "description");
    }

    [TestMethod]
    public async Task DescribeView_QuickFindWithoutDescription()
    {
        var harness = new ViewHarness();
        harness.Views[ViewHarness.QuickFind]["description"] = null;

        var result = Fixtures.Json(await harness.Call("describe_view", "{\"view\":\"00000000-0000-0000-0000-000000000004\"}"));

        Assert.IsNull(result["description"]);
        Assert.AreEqual("{\"type\":\"or\",\"quickFind\":true,\"conditions\":[{\"column\":\"name\",\"operator\":\"like\",\"value\":\"{0}\"}]}", result["filter"]!.ToJsonString());
        Assert.AreEqual(("quickFind", true), ((string?)result["queryTypeName"], (bool?)result["isQuickFind"]));
        Assert.AreEqual("[]", result["sort"]!.ToJsonString());
    }

    [TestMethod]
    public async Task DescribeView_OtherTableAndMissingState_AreReadAsGiven()
    {
        var harness = new ViewHarness();
        harness.Views[ViewHarness.Active]["returnedtypecode"] = "systemuser";
        harness.Views[ViewHarness.Active]["statecode"] = null;

        var result = await harness.Call("describe_view", "{\"view\":\"00000000-0000-0000-0000-00000000000a\"}");

        Assert.AreEqual("systemuser", (string?)Fixtures.Json(result)["table"]);
        Assert.AreEqual("active", (string?)Fixtures.Json(result)["state"]);
    }

    [TestMethod]
    public async Task DescribeView_TooLarge_Fails()
    {
        var harness = new ViewHarness(budget: McpSettings.MinResponseBudget);

        Assert.AreEqual("mcp.customizing.responseTooLarge", Fixtures.ErrorCode(await harness.Call("describe_view", "{\"view\":\"00000000-0000-0000-0000-00000000000a\"}")));
    }
}
