// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Writes;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class ViewWriteToolsTests
{
    private const string ActiveId = "00000000-0000-0000-0000-00000000000a";
    private const string CustomId = "00000000-0000-0000-0000-00000000000c";
    private const string Publish = "<importexportxml><entities><entity>account</entity></entities></importexportxml>";

    private static readonly string Structured =
        new JsonObject
        {
            ["table"] = "account",
            ["solution"] = "AcmeDev",
            ["name"] = new JsonObject { ["1033"] = "Big accounts", ["1031"] = "Große Firmen" },
            ["description"] = "Accounts with owners",
            ["columns"] = new JsonArray("name", new JsonObject { ["name"] = "own.fullname", ["width"] = 90 }),
            ["links"] = new JsonArray(new JsonObject
            {
                ["alias"] = "own",
                ["table"] = "systemuser",
                ["from"] = "systemuserid",
                ["to"] = "ownerid",
                ["filter"] = new JsonObject { ["conditions"] = new JsonArray(new JsonObject { ["column"] = "isdisabled", ["value"] = false }) },
            }),
            ["sort"] = new JsonArray(new JsonObject { ["column"] = "name", ["descending"] = true }),
            ["filter"] = new JsonObject
            {
                ["type"] = "or",
                ["conditions"] = new JsonArray(
                    new JsonObject { ["column"] = "statecode", ["operator"] = "eq", ["value"] = 0 },
                    new JsonObject { ["column"] = "own.fullname", ["operator"] = "in", ["values"] = new JsonArray("a", true) }),
                ["filters"] = new JsonArray(new JsonObject { ["conditions"] = new JsonArray(new JsonObject { ["column"] = "createdon", ["operator"] = "today" }) }),
            },
        }.ToJsonString();

    private static string Args(string json, params (string Name, JsonNode? Value)[] changes)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        foreach (var (name, value) in changes)
        {
            if (value is null)
            {
                node.Remove(name);
            }
            else
            {
                node[name] = value;
            }
        }

        return node.ToJsonString();
    }

    private static string Update(params (string Name, JsonNode? Value)[] changes) =>
        Args("{\"view\":\"" + CustomId + "\",\"solution\":\"AcmeDev\"}", changes);

    [TestMethod]
    public async Task CreateView_Preview_ChecksAndShowsTheNewView_WithoutWriting()
    {
        var harness = new ViewHarness();

        var preview = Fixtures.Json(await harness.Call("create_view", Structured))["preview"]!.AsObject();

        Assert.AreEqual("create_view", (string?)preview["operation"]);
        Assert.AreEqual("AcmeDev", (string?)preview["solution"]);
        Assert.AreEqual("{\"1031\":{\"new\":\"Große Firmen\"},\"1033\":{\"new\":\"Big accounts\"}}", preview["name"]!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Assert.AreEqual("{\"new\":\"Accounts with owners\"}", preview["description"]!.ToJsonString());
        Assert.IsNull(preview["isDefault"]);
        var view = preview["view"]!.AsObject();
        Assert.AreEqual("[{\"name\":\"name\",\"width\":150},{\"name\":\"own.fullname\",\"width\":90}]", view["columns"]!.ToJsonString());
        Assert.AreEqual("own", (string?)view["links"]![0]!["alias"]);
        Assert.AreEqual("outer", (string?)view["links"]![0]!["linkType"]);
        Assert.AreEqual("{\"type\":\"and\",\"conditions\":[{\"column\":\"isdisabled\",\"operator\":\"eq\",\"value\":\"0\"}]}", view["links"]![0]!["filter"]!.ToJsonString());
        Assert.AreEqual(
            "{\"type\":\"or\",\"conditions\":[{\"column\":\"statecode\",\"operator\":\"eq\",\"value\":\"0\"},{\"column\":\"own.fullname\",\"operator\":\"in\",\"values\":[\"a\",\"1\"]}],"
            + "\"filters\":[{\"type\":\"and\",\"conditions\":[{\"column\":\"createdon\",\"operator\":\"today\"}]}]}",
            view["filter"]!.ToJsonString());
        Assert.AreEqual("[{\"column\":\"name\",\"descending\":true}]", view["sort"]!.ToJsonString());
        Assert.AreEqual(0, harness.Written.Count);
        CollectionAssert.AreEqual(new[] { "RetrieveMetadataChanges", "RetrieveMetadataChanges", "RetrieveProvisionedLanguages" }, harness.RequestNames.ToArray());
        var schema = harness.Requests.OfType<RetrieveMetadataChangesRequest>().Last().Query;
        CollectionAssert.AreEqual(new[] { "account", "systemuser" }, schema.Criteria.Conditions.Select(condition => (string)condition.Value).ToArray());
        Assert.AreEqual(Microsoft.Xrm.Sdk.Query.LogicalOperator.Or, schema.Criteria.FilterOperator);
        CollectionAssert.AreEqual(new[] { "LogicalName", "ObjectTypeCode", "PrimaryIdAttribute", "PrimaryNameAttribute", "Attributes" }, schema.Properties.PropertyNames.ToArray());
        CollectionAssert.AreEqual(new[] { "LogicalName", "IsValidForRead", "IsValidForGrid" }, schema.AttributeQuery.Properties.PropertyNames.ToArray());
        Assert.AreEqual(WriteAudit.Preview, harness.Audit.Entries.Single().Stage);
    }

    [TestMethod]
    public async Task CreateView_Confirmed_CreatesLabelsAddsToSolutionAndPublishes()
    {
        var harness = new ViewHarness();

        var result = Fixtures.Json(await harness.PreviewAndConfirm("create_view", Structured));

        Assert.AreEqual("executed", (string?)result["status"]);
        Assert.AreEqual(ViewHarness.Created.ToString(), (string?)result["id"]);
        Assert.AreEqual("account", (string?)result["published"]);
        StringAssert.Contains((string?)result["nextStep"], "dvt solution export");
        var (operation, entity) = harness.Written.Single();
        Assert.AreEqual(("create", "savedquery"), (operation, entity.LogicalName));
        Assert.AreEqual(("Große Firmen", "Accounts with owners", "account", 0), ((string)entity["name"], (string)entity["description"], (string)entity["returnedtypecode"], (int)entity["querytype"]));
        Assert.IsFalse(entity.Contains("isdefault"));
        StringAssert.Contains((string)entity["fetchxml"], "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" visible=\"false\" link-type=\"outer\" alias=\"own\"><attribute name=\"fullname\" />", StringComparison.Ordinal);
        Assert.AreEqual(
            "<grid name=\"resultset\" object=\"1\" jump=\"name\" select=\"1\" icon=\"1\" preview=\"1\"><row name=\"result\" id=\"accountid\"><cell name=\"name\" width=\"150\" /><cell name=\"own.fullname\" width=\"90\" /></row></grid>",
            (string)entity["layoutxml"]);
        CollectionAssert.AreEqual(
            new[] { "RetrieveMetadataChanges", "RetrieveMetadataChanges", "RetrieveProvisionedLanguages", "SetLocLabels", "AddSolutionComponent", "PublishXml" },
            harness.RequestNames.ToArray());
        var labels = harness.Single<SetLocLabelsRequest>();
        Assert.AreEqual(("savedquery", ViewHarness.Created, "name"), (labels.EntityMoniker.LogicalName, labels.EntityMoniker.Id, labels.AttributeName));
        CollectionAssert.AreEqual(new[] { "1031=Große Firmen", "1033=Big accounts" }, labels.Labels.Select(label => label.LanguageCode + "=" + label.Label).ToArray());
        var component = harness.Single<AddSolutionComponentRequest>();
        Assert.AreEqual((ViewHarness.Created, 26, "AcmeDev", false), (component.ComponentId, component.ComponentType, component.SolutionUniqueName, component.AddRequiredComponents));
        Assert.AreEqual(Publish, harness.Single<PublishXmlRequest>().ParameterXml);
        Assert.AreEqual(ViewHarness.Created, harness.Audit.Entries[^1].RecordId);
    }

    [TestMethod]
    public async Task CreateView_AsDefault_ClearsTheFormerDefault()
    {
        var harness = new ViewHarness();
        harness.Listed.Add(new Entity("savedquery", ViewHarness.Active) { ["name"] = "Active Accounts", ["returnedtypecode"] = "account" });
        var json = Args(Structured, ("isDefault", true), ("name", "Big"), ("description", null));

        var preview = Fixtures.Json(await harness.Call("create_view", json))["preview"]!;
        Assert.IsTrue((bool)preview["isDefault"]!);
        Assert.AreEqual("[{\"id\":\"" + ActiveId + "\",\"name\":\"Active Accounts\"}]", preview["previousDefault"]!.ToJsonString());
        var query = harness.Queries.Single();
        CollectionAssert.AreEqual(
            new[] { "returnedtypecode Equal 1", "querytype Equal 0", "isdefault Equal True", "savedqueryid NotEqual " + Guid.Empty },
            query.Criteria.Conditions.Select(condition => condition.AttributeName + " " + condition.Operator + " " + condition.Values.Single()).ToArray());
        CollectionAssert.AreEqual(new[] { "savedqueryid", "name", "returnedtypecode", "querytype" }, query.ColumnSet.Columns.ToArray());

        await harness.PreviewAndConfirm("create_view", json);

        var created = harness.Written[0].Entity;
        Assert.AreEqual(("Big", true), ((string)created["name"], (bool)created["isdefault"]));
        Assert.IsFalse(created.Contains("description"));
        var cleared = harness.Written[1];
        Assert.AreEqual(("update", ViewHarness.Active, false), (cleared.Operation, cleared.Entity.Id, (bool)cleared.Entity["isdefault"]));
        Assert.AreEqual(1, cleared.Entity.Attributes.Count);
        CollectionAssert.AreEqual(new[] { ViewHarness.Active, ViewHarness.Created }, harness.Requests.OfType<AddSolutionComponentRequest>().Select(request => request.ComponentId).ToArray());
        Assert.IsFalse(harness.RequestNames.Contains("SetLocLabels"));
    }

    [TestMethod]
    public async Task CreateView_FromRawXml()
    {
        var harness = new ViewHarness();
        var json = "{\"table\":\"account\",\"solution\":\"AcmeDev\",\"name\":\"Raw\",\"fetchXml\":" + System.Text.Json.JsonSerializer.Serialize(ViewHarness.Fetch)
            + ",\"layoutXml\":" + System.Text.Json.JsonSerializer.Serialize(ViewHarness.Layout) + "}";

        await harness.PreviewAndConfirm("create_view", json);

        Assert.AreEqual(ViewHarness.Fetch, (string)harness.Written.Single().Entity["fetchxml"]);
        Assert.AreEqual(1, harness.Requests.OfType<RetrieveMetadataChangesRequest>().Count());
        Assert.AreEqual("mcp.tool.argumentMissing", Fixtures.ErrorCode(await harness.Call("create_view", Args(json, ("layoutXml", null)))));
        Assert.AreEqual("mcp.customizing.view.sourceAmbiguous", Fixtures.ErrorCode(await harness.Call("create_view", Args(json, ("sort", new JsonArray())))));
    }

    [TestMethod]
    public async Task CreateView_CopyOfAnotherView_KeepsItsQuery()
    {
        var harness = new ViewHarness();
        var json = "{\"table\":\"account\",\"solution\":\"AcmeDev\",\"name\":\"Copy\",\"copyFrom\":\"" + ActiveId + "\",\"sort\":[{\"column\":\"createdon\"}]}";

        var preview = Fixtures.Json(await harness.Call("create_view", json))["preview"]!;
        await harness.PreviewAndConfirm("create_view", json);

        Assert.AreEqual("{\"id\":\"" + ActiveId + "\",\"name\":\"Active Accounts\"}", preview["copyFrom"]!.ToJsonString());
        var fetch = (string)harness.Written.Single().Entity["fetchxml"];
        StringAssert.Contains(fetch, "<order attribute=\"createdon\" descending=\"false\" /><filter type=\"and\">", StringComparison.Ordinal);
        Assert.AreEqual(ViewHarness.Layout, (string)harness.Written.Single().Entity["layoutxml"]);
    }

    [TestMethod]
    public async Task CreateView_CopyOfAQuickFindView_MustDropTheSearch()
    {
        var harness = new ViewHarness();
        var json = "{\"table\":\"account\",\"solution\":\"AcmeDev\",\"name\":\"Copy\",\"copyFrom\":\"00000000-0000-0000-0000-000000000004\"}";

        Assert.AreEqual("customizing.view.quickFindNotAllowed", Fixtures.ErrorCode(await harness.Call("create_view", json)));
        await harness.Call("create_view", json[..^1] + ",\"filter\":{}}");
        Assert.IsTrue(Fixtures.Json(await harness.Call("create_view", json[..^1] + ",\"filter\":{\"conditions\":[]}}"))["preview"]!["view"]!["filter"] is null);
    }

    [TestMethod]
    public async Task CreateView_CopyOfAViewOfAnotherTable_IsRefused()
    {
        var harness = new ViewHarness();
        harness.Views[ViewHarness.Custom]["returnedtypecode"] = "contact";

        var result = await harness.Call("create_view", "{\"table\":\"account\",\"solution\":\"AcmeDev\",\"name\":\"Copy\",\"copyFrom\":\"" + CustomId + "\"}");

        Assert.AreEqual("mcp.customizing.view.otherTable", Fixtures.ErrorCode(result));
        StringAssert.Contains(Fixtures.Json(result)["error"]!["message"]!.GetValue<string>(), "contact");
    }

    [TestMethod]
    [DataRow("name", "mcp.tool.argumentMissing")]
    [DataRow("columns", "mcp.tool.argumentMissing")]
    [DataRow("solution", "mcp.tool.argumentMissing")]
    public async Task CreateView_RequiredArguments(string removed, string error)
    {
        var harness = new ViewHarness();

        var result = await harness.Call("create_view", Args(Structured, (removed, null)));

        Assert.AreEqual(error, Fixtures.ErrorCode(result));
        StringAssert.Contains(Fixtures.Json(result)["error"]!["message"]!.GetValue<string>(), removed);
    }

    [TestMethod]
    public async Task CreateView_TableMissingFromTheLiveMetadata_IsUnknown()
    {
        var harness = new ViewHarness();
        harness.Metadata.RemoveAt(0);

        Assert.AreEqual("customizing.view.tableUnknown", Fixtures.ErrorCode(await harness.Call("create_view", Structured)));
    }

    [TestMethod]
    [DataRow("{\"columns\":[\"secret\"]}", "customizing.view.columnNotReadable")]
    [DataRow("{\"columns\":[\"owneridname\"]}", "customizing.view.columnNotForGrid")]
    [DataRow("{\"columns\":[\"nope\"]}", "customizing.view.columnUnknown")]
    [DataRow("{\"columns\":[\"plain\"]}", null)]
    [DataRow("{\"columns\":[\"x.name\"]}", "customizing.view.aliasUnknown")]
    [DataRow("{\"columns\":[\"b.name\"],\"links\":[{\"alias\":\"b\",\"table\":\"bare\",\"from\":\"bareid\",\"to\":\"ownerid\"}]}", "customizing.view.columnUnknown")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":[{\"column\":\"name\",\"operator\":\"nope\",\"value\":1}]}}", "customizing.view.operatorUnknown")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":[{\"column\":\"name\",\"operator\":\"eq\"}]}}", "customizing.view.operatorValues")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"quickFind\":true,\"conditions\":[{\"column\":\"name\",\"operator\":\"like\",\"value\":\"{0}\"}]}}", "customizing.view.quickFindNotAllowed")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"quickFind\":false,\"conditions\":[{\"column\":\"name\",\"operator\":\"like\",\"value\":\"a\"}]}}", null)]
    [DataRow("{\"columns\":[{\"name\":\"name\",\"width\":0}]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[{\"name\":\"name\",\"width\":\"wide\"}]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[{\"width\":10}]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\" \"]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[1]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"type\":1}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":\"name\"}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"sort\":[{\"column\":\"name\",\"descending\":\"yes\"}]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"sort\":[{\"column\":\"name\",\"descending\":false}]}", null)]
    [DataRow("{\"columns\":[\"name\"],\"filter\":[]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"type\":\"xor\"}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"type\":\"and\",\"conditions\":[{\"column\":\"name\",\"value\":1}]}}", null)]
    [DataRow("{\"columns\":[\"name\"],\"links\":[{\"alias\":\"u\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"ownerid\",\"linkType\":\"outer\"}]}", null)]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":{}}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"quickFind\":1}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":[{\"column\":\"name\",\"value\":{}}]}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":[{\"column\":\"name\",\"operator\":\"\",\"value\":1}]}}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\"],\"filter\":{\"conditions\":[{\"column\":\"name\",\"value\":1.5}]}}", null)]
    [DataRow("{\"columns\":[\"name\"],\"links\":[{\"alias\":\"u\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"ownerid\",\"linkType\":\"left\"}]}", "mcp.tool.argumentInvalid")]
    [DataRow("{\"columns\":[\"name\",\"u.fullname\"],\"links\":[{\"alias\":\"u\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"ownerid\",\"linkType\":\"inner\",\"filter\":null,\"links\":[]}]}", null)]
    [DataRow("{\"columns\":[\"name\",\"x.fullname\"],\"links\":[{\"alias\":\"u\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"ownerid\",\"links\":[{\"alias\":\"x\",\"table\":\"systemuser\",\"from\":\"systemuserid\",\"to\":\"systemuserid\"}]}]}", null)]
    [DataRow("{\"columns\":[\"name\"],\"links\":[{\"alias\":\"u\",\"table\":\"systemuser\",\"from\":\"systemuserid\"}]}", "mcp.tool.argumentInvalid")]
    public async Task CreateView_ChecksTheStructuredArguments(string content, string? error)
    {
        var harness = new ViewHarness();
        var json = Args(content, ("table", "account"), ("solution", "AcmeDev"), ("name", "N"));

        var result = await harness.Call("create_view", json);

        Assert.AreEqual(error ?? "confirmationRequired", error is null ? (string?)Fixtures.Json(result)["status"] : Fixtures.ErrorCode(result));
    }

    [TestMethod]
    public async Task UpdateView_Preview_ListsChangedSections()
    {
        var harness = new ViewHarness();
        harness.Labels[(ViewHarness.Custom, "description")] = ViewHarness.Label(("Old", 1033), ("Alt", 1031));
        var json = Update(("columns", new JsonArray(new JsonObject { ["name"] = "createdon", ["width"] = 80 }, "name")), ("name", "Renamed"), ("description", new JsonObject { ["1031"] = "Neu" }));

        var preview = Fixtures.Json(await harness.Call("update_view", json))["preview"]!.AsObject();

        Assert.AreEqual((CustomId, "My Custom", "public", "AcmeDev"), ((string?)preview["view"], (string?)preview["name"], (string?)preview["queryType"], (string?)preview["solution"]));
        var changes = preview["changes"]!.AsObject();
        CollectionAssert.AreEqual(new[] { "columns", "name", "description" }, changes.Select(pair => pair.Key).ToArray());
        Assert.AreEqual(
            "{\"current\":[{\"name\":\"name\",\"width\":300},{\"name\":\"createdon\",\"width\":125}],\"new\":[{\"name\":\"createdon\",\"width\":80},{\"name\":\"name\",\"width\":150}]}",
            changes["columns"]!.ToJsonString());
        Assert.AreEqual("{\"current\":\"My Custom\",\"new\":\"Renamed\"}", changes["name"]!.ToJsonString());
        Assert.AreEqual("{\"1031\":{\"current\":\"Alt\",\"new\":\"Neu\"}}", changes["description"]!.ToJsonString());
        Assert.AreEqual(0, harness.Written.Count);
    }

    [TestMethod]
    public async Task UpdateView_Confirmed_UpdatesTheQueryAndLabels()
    {
        var harness = new ViewHarness();
        harness.Labels[(ViewHarness.Custom, "description")] = ViewHarness.Label(("Old", 1033), ("Alt", 1031));
        var json = Update(("sort", new JsonArray()), ("name", "Renamed"), ("description", new JsonObject { ["1031"] = "Neu" }));

        var result = Fixtures.Json(await harness.PreviewAndConfirm("update_view", json));

        Assert.AreEqual(("executed", "account"), ((string?)result["status"], (string?)result["published"]));
        Assert.IsNull(result["id"]);
        var entity = harness.Written.Single().Entity;
        Assert.AreEqual(("update", ViewHarness.Custom), (harness.Written.Single().Operation, entity.Id));
        CollectionAssert.AreEquivalent(new[] { "fetchxml", "layoutxml", "name" }, entity.Attributes.Keys.ToArray());
        Assert.IsFalse(((string)entity["fetchxml"]).Contains("<order", StringComparison.Ordinal));
        Assert.AreEqual(ViewHarness.Layout, (string)entity["layoutxml"]);
        var labels = harness.Single<SetLocLabelsRequest>();
        Assert.AreEqual("description", labels.AttributeName);
        CollectionAssert.AreEqual(new[] { "1031=Neu", "1033=Old" }, labels.Labels.Select(label => label.LanguageCode + "=" + label.Label).ToArray());
        Assert.AreEqual(CustomId, harness.Single<AddSolutionComponentRequest>().ComponentId.ToString());
        Assert.AreEqual(Publish, harness.Single<PublishXmlRequest>().ParameterXml);
    }

    [TestMethod]
    public async Task UpdateView_LabelsOnly_SendsNoUpdate()
    {
        var harness = new ViewHarness();
        var json = Update(("name", new JsonObject { ["1031"] = "Meine" }), ("description", new JsonObject { ["1033"] = "Mine" }));

        await harness.Call("update_view", json);
        Assert.AreEqual(1, harness.Requests.OfType<RetrieveProvisionedLanguagesRequest>().Count());
        await harness.PreviewAndConfirm("update_view", json);

        Assert.AreEqual(0, harness.Written.Count);
        Assert.AreEqual("1031=Meine", string.Join(",", harness.Requests.OfType<SetLocLabelsRequest>().First().Labels.Select(label => label.LanguageCode + "=" + label.Label)));
    }

    [TestMethod]
    public async Task UpdateView_RawLayout_KeepsTheFetch()
    {
        var harness = new ViewHarness();
        var layout = ViewHarness.Layout.Replace("width=\"300\"", "width=\"200\"", StringComparison.Ordinal);

        await harness.PreviewAndConfirm("update_view", Update(("layoutXml", layout)));

        var entity = harness.Written.Single().Entity;
        Assert.AreEqual((ViewHarness.Fetch, layout), ((string)entity["fetchxml"], (string)entity["layoutxml"]));
    }

    [TestMethod]
    public async Task UpdateView_MakeDefault_ClearsTheFormerDefault()
    {
        var harness = new ViewHarness();
        harness.Listed.Add(new Entity("savedquery", ViewHarness.Active) { ["name"] = "Active Accounts" });

        var preview = Fixtures.Json(await harness.Call("update_view", Update(("isDefault", true))))["preview"]!["changes"]!;
        await harness.PreviewAndConfirm("update_view", Update(("isDefault", true)));

        Assert.IsTrue((bool)preview["isDefault"]!);
        Assert.AreEqual("savedqueryid NotEqual " + CustomId, harness.Queries.Single().Criteria.Conditions.Select(condition => condition.AttributeName + " " + condition.Operator + " " + condition.Values.Single()).Last());
        Assert.AreEqual((ViewHarness.Custom, true), (harness.Written[0].Entity.Id, (bool)harness.Written[0].Entity["isdefault"]));
        Assert.AreEqual(1, harness.Written[0].Entity.Attributes.Count);
        Assert.AreEqual((ViewHarness.Active, false), (harness.Written[1].Entity.Id, (bool)harness.Written[1].Entity["isdefault"]));
    }

    [TestMethod]
    [DataRow(CustomId, "{\"isDefault\":false}", "mcp.tool.argumentInvalid")]
    [DataRow(ActiveId, "{\"isDefault\":true}", "mcp.tool.argumentMissing")]
    [DataRow(CustomId, "{}", "mcp.tool.argumentMissing")]
    [DataRow(CustomId, "{\"columns\":[{\"name\":\"name\",\"width\":300},{\"name\":\"createdon\",\"width\":125}],\"sort\":[{\"column\":\"name\"}]}", "mcp.tool.argumentMissing")]
    [DataRow("00000000-0000-0000-0000-000000000010", "{\"isDefault\":true}", "mcp.customizing.view.inactive")]
    [DataRow("00000000-0000-0000-0000-00000000000f", "{\"name\":\"x\"}", "mcp.customizing.view.notCustomizable")]
    [DataRow("00000000-0000-0000-0000-000000000004", "{\"filter\":{\"conditions\":[{\"column\":\"statecode\",\"value\":0}]}}", "customizing.view.quickFindMissing")]
    [DataRow(CustomId, "{\"name\":{}}", "mcp.tool.argumentInvalid")]
    [DataRow(CustomId, "{\"name\":{\"1036\":\"x\"}}", "mcp.customizing.languageNotProvisioned")]
    [DataRow(CustomId, "{\"fetchXml\":\"<fetch>\"}", "customizing.view.xmlInvalid")]
    public async Task UpdateView_Refusals(string view, string content, string error)
    {
        var harness = new ViewHarness();

        var result = await harness.Call("update_view", Args(content, ("view", view), ("solution", "AcmeDev")));

        Assert.AreEqual(error, Fixtures.ErrorCode(result));
        if (error == "mcp.tool.argumentMissing")
        {
            StringAssert.Contains(Fixtures.Json(result)["error"]!["message"]!.GetValue<string>(), "columns");
        }

        Assert.AreEqual(0, harness.Written.Count);
    }

    [TestMethod]
    public async Task UpdateView_TableWithoutPrimaryKey_NamesAnEmptyKey()
    {
        var harness = new ViewHarness();
        harness.Metadata[0].With(nameof(Microsoft.Xrm.Sdk.Metadata.EntityMetadata.PrimaryIdAttribute), null);

        var result = await harness.Call("update_view", Update(("sort", new JsonArray())));

        Assert.AreEqual("customizing.view.rowIdMismatch", Fixtures.ErrorCode(result));
        StringAssert.EndsWith(Fixtures.Json(result)["error"]!["message"]!.GetValue<string>(), "primary key . (customizing.view.rowIdMismatch)");
    }

    [TestMethod]
    public async Task UpdateView_QuickFindView_KeepsItsSearch()
    {
        var harness = new ViewHarness();

        await harness.PreviewAndConfirm("update_view", "{\"view\":\"00000000-0000-0000-0000-000000000004\",\"solution\":\"AcmeDev\",\"columns\":[{\"name\":\"name\",\"width\":250}]}");

        StringAssert.Contains((string)harness.Written.Single().Entity["fetchxml"], "isquickfindfields=\"1\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task UpdateView_NotOnDev_IsRefused()
    {
        var harness = new ViewHarness(EnvironmentType.Test);

        var names = harness.Dispatcher.List().Tools.Select(tool => tool.Name).ToArray();

        CollectionAssert.IsSubsetOf(new[] { "list_views", "describe_view" }, names);
        Assert.IsFalse(names.Intersect(new[] { "create_view", "update_view", "delete_view", "set_default_view" }).Any());
        Assert.AreEqual("mcp.tool.unknown", Fixtures.ErrorCode(await harness.Call("update_view", Update(("name", "x")))));
    }

    [TestMethod]
    public async Task DeleteView_Confirmed_DeletesAndPublishes()
    {
        var harness = new ViewHarness();
        var json = "{\"view\":\"" + CustomId + "\"}";

        var preview = Fixtures.Json(await harness.Call("delete_view", json))["preview"]!;
        var result = Fixtures.Json(await harness.PreviewAndConfirm("delete_view", json));

        Assert.AreEqual((CustomId, "My Custom", "account"), ((string?)preview["view"], (string?)preview["name"], (string?)preview["table"]));
        Assert.AreEqual("account", (string?)result["published"]);
        Assert.AreEqual(("delete", "savedquery", ViewHarness.Custom), (harness.Written.Single().Operation, harness.Written.Single().Entity.LogicalName, harness.Written.Single().Entity.Id));
        CollectionAssert.AreEqual(new[] { "PublishXml" }, harness.RequestNames.ToArray());
    }

    [TestMethod]
    [DataRow("00000000-0000-0000-0000-000000000004", "mcp.customizing.view.notPublic")]
    [DataRow("00000000-0000-0000-0000-00000000000e", "mcp.customizing.view.managed")]
    [DataRow(ActiveId, "mcp.customizing.view.isDefault")]
    [DataRow("00000000-0000-0000-0000-00000000000d", "mcp.customizing.view.systemRequired")]
    public async Task DeleteView_Refusals(string view, string error)
    {
        var harness = new ViewHarness();

        var result = await harness.Call("delete_view", "{\"view\":\"" + view + "\"}");

        Assert.AreEqual(error, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, harness.Written.Count);
    }

    [TestMethod]
    public async Task SetDefaultView_Confirmed_SwapsTheDefault()
    {
        var harness = new ViewHarness();
        harness.Listed.Add(new Entity("savedquery", ViewHarness.Active) { ["name"] = "Active Accounts" });
        var json = "{\"view\":\"" + CustomId + "\",\"solution\":\"AcmeDev\"}";

        var preview = Fixtures.Json(await harness.Call("set_default_view", json))["preview"]!;
        var result = Fixtures.Json(await harness.PreviewAndConfirm("set_default_view", json));

        Assert.AreEqual((CustomId, "My Custom", "AcmeDev"), ((string?)preview["view"], (string?)preview["name"], (string?)preview["solution"]));
        Assert.AreEqual("account", (string?)result["published"]);
        Assert.AreEqual("[{\"id\":\"" + ActiveId + "\",\"name\":\"Active Accounts\"}]", preview["previousDefault"]!.ToJsonString());
        Assert.AreEqual((ViewHarness.Custom, true), (harness.Written[0].Entity.Id, (bool)harness.Written[0].Entity["isdefault"]));
        Assert.AreEqual((ViewHarness.Active, false), (harness.Written[1].Entity.Id, (bool)harness.Written[1].Entity["isdefault"]));
        CollectionAssert.AreEqual(new[] { ViewHarness.Active, ViewHarness.Custom }, harness.Requests.OfType<AddSolutionComponentRequest>().Select(request => request.ComponentId).ToArray());
        Assert.AreEqual(Publish, harness.Single<PublishXmlRequest>().ParameterXml);
    }

    [TestMethod]
    [DataRow("00000000-0000-0000-0000-00000000000f", "mcp.customizing.view.notCustomizable")]
    [DataRow("00000000-0000-0000-0000-000000000004", "mcp.customizing.view.notPublic")]
    [DataRow("00000000-0000-0000-0000-000000000010", "mcp.customizing.view.inactive")]
    public async Task SetDefaultView_Refusals(string view, string error)
    {
        var harness = new ViewHarness();

        Assert.AreEqual(error, Fixtures.ErrorCode(await harness.Call("set_default_view", "{\"view\":\"" + view + "\",\"solution\":\"AcmeDev\"}")));
    }

    [TestMethod]
    public async Task DeniedTables_AreRefused()
    {
        var harness = new ViewHarness(access: new D365Tools.Mcp.Safeguards.AccessPolicy([], ["systemuser"], []));

        Assert.AreEqual("mcp.access.tableDenied", Fixtures.ErrorCode(await harness.Call("create_view", Structured)));
        harness.Views[ViewHarness.Custom]["returnedtypecode"] = "systemuser";
        Assert.AreEqual("mcp.access.tableDenied", Fixtures.ErrorCode(await harness.Call("delete_view", "{\"view\":\"" + CustomId + "\"}")));
        Assert.IsFalse(harness.Requests.OfType<RetrieveMetadataChangesRequest>().Any(request => request.Query.Criteria.Conditions.Any(condition => (string)condition.Value == "systemuser")));
    }

    [TestMethod]
    public async Task ViewTools_AreInTheCustomizingToolset()
    {
        var harness = new ViewHarness();

        var names = harness.Dispatcher.List().Tools.Select(tool => tool.Name).ToArray();

        CollectionAssert.IsSubsetOf(new[] { "list_views", "describe_view", "create_view", "update_view", "delete_view", "set_default_view" }, names);
        await Task.CompletedTask;
    }
}
