// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Customizing;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Solutions.Customizing;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class FormToolsTests
{
    private const string MainId = "00000000-0000-0000-0000-0000000000f1";

    private static readonly System.Text.Json.JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Update(params JsonNode[] operations) =>
        new JsonObject { ["form"] = MainId, ["solution"] = "AcmeDev", ["operations"] = new JsonArray(operations) }.ToJsonString();

    private static JsonObject Op(string op, params (string Name, JsonNode? Value)[] fields)
    {
        var json = new JsonObject { ["op"] = op };
        foreach (var (name, value) in fields)
        {
            json[name] = value;
        }

        return json;
    }

    private static JsonObject Without(JsonObject json, params string[] names)
    {
        foreach (var name in names)
        {
            json.Remove(name);
        }

        return json;
    }

    private static async Task<string> Error(FormHarness harness, string json) => Fixtures.ErrorCode(await harness.Call("update_form", json));

    [TestMethod]
    public async Task ListForms_QueriesByTypeCodeAndType_AndSummarizes()
    {
        var harness = new FormHarness();
        harness.Listed.Add(harness.Records[FormHarness.Main]);
        harness.Listed.Add(harness.Records[FormHarness.Card]);

        var result = Fixtures.Json(await harness.Call("list_forms", """{"table":"account","type":"main"}"""));

        Assert.AreEqual(
            "{\"table\":\"account\",\"forms\":[{\"id\":\"00000000-0000-0000-0000-0000000000f1\",\"name\":\"Information\",\"type\":\"main\",\"isDefault\":true,\"state\":\"active\",\"managed\":false,\"customizable\":true,\"description\":\"The main form\"},"
            + "{\"id\":\"00000000-0000-0000-0000-0000000000f2\",\"name\":\"Card\",\"type\":\"card\",\"isDefault\":false,\"state\":\"inactive\",\"managed\":true,\"customizable\":true}]}",
            result.ToJsonString());
        var query = harness.Queries.Single();
        Assert.AreEqual("systemform", query.EntityName);
        CollectionAssert.AreEqual(new[] { "formid", "name", "type", "objecttypecode", "description", "isdefault", "formactivationstate", "ismanaged", "iscustomizable" }, query.ColumnSet.Columns.ToArray());
        Assert.AreEqual(("account", 2, false), (harness.Audit.Entries.Single().Table, harness.Audit.Entries.Single().Rows, harness.Audit.Entries.Single().Truncated));
        CollectionAssert.AreEqual(new object[] { "objecttypecode", 1, "type", 2 }, query.Criteria.Conditions.SelectMany(condition => new[] { condition.AttributeName, condition.Values.Single() }).ToArray());
        CollectionAssert.AreEqual(new[] { "type", "name" }, query.Orders.Select(order => order.AttributeName).ToArray());
        Assert.IsTrue(query.Orders.All(order => order.OrderType == OrderType.Ascending));
    }

    [TestMethod]
    public async Task ListForms_IsCutToTheBudget()
    {
        var harness = new FormHarness(budget: 1000);
        for (var index = 0; index < 20; index++)
        {
            harness.Listed.Add(harness.Records[FormHarness.Main]);
        }

        var result = await harness.Call("list_forms", """{"table":"account"}""");

        Assert.IsTrue(Fixtures.Text(result).Length <= 1000);
        Assert.IsTrue((bool)Fixtures.Json(result)["truncated"]!);
        Assert.IsTrue(harness.Audit.Entries.Single().Truncated);
        Assert.IsTrue(harness.Audit.Entries.Single().Rows < 20);
    }

    [TestMethod]
    public async Task ListForms_WithoutType_AndWithAnUnknownType()
    {
        var harness = new FormHarness();

        var all = Fixtures.Json(await harness.Call("list_forms", """{"table":"account"}"""));

        Assert.AreEqual("{\"table\":\"account\",\"forms\":[]}", all.ToJsonString());
        Assert.AreEqual(1, harness.Queries.Single().Criteria.Conditions.Count);
        Assert.AreEqual("mcp.tool.argumentInvalid", Fixtures.ErrorCode(await harness.Call("list_forms", """{"table":"account","type":"tablet"}""")));
    }

    [TestMethod]
    public async Task DescribeForm_ReturnsTheRenderedLayoutMapAndProblems()
    {
        var harness = new FormHarness();

        var result = Fixtures.Json(await harness.Call("describe_form", "{\"form\":\"" + MainId + "\"}"));

        Assert.AreEqual(Expected.Describe, result.ToJsonString(Relaxed));
        Assert.IsTrue(harness.Columns.Single().Columns.Contains("formxml"));
        Assert.AreEqual("account", harness.Audit.Entries.Single().Table);
    }

    [TestMethod]
    public async Task DescribeForm_OneTab_WithTheRawXml()
    {
        var harness = new FormHarness();

        var result = Fixtures.Json(await harness.Call("describe_form", "{\"form\":\"" + MainId + "\",\"tab\":\"{11111111-0000-0000-0000-000000000002}\",\"formXml\":true}"));

        Assert.AreEqual("more", (string?)result["tabs"]![0]!["name"]);
        Assert.AreEqual(1, result["tabs"]!.AsArray().Count);
        Assert.IsNull(result["header"]);
        StringAssert.StartsWith((string?)result["map"], "Section \"\" (extra), columns layout, 1 column\n", StringComparison.Ordinal);
        Assert.IsNull(result["tabs"]![0]!["label"]);
        Assert.AreEqual(FormHarness.Form, (string?)result["formXml"]);
        Assert.AreEqual("customizing.form.tabUnknown", Fixtures.ErrorCode(await harness.Call("describe_form", "{\"form\":\"" + MainId + "\",\"tab\":\"nope\"}")));
    }

    [TestMethod]
    public async Task DescribeForm_OverTheBudget_IsRefused()
    {
        var harness = new FormHarness(budget: 1000);

        Assert.AreEqual("mcp.customizing.responseTooLarge", Fixtures.ErrorCode(await harness.Call("describe_form", "{\"form\":\"" + MainId + "\"}")));
    }

    [TestMethod]
    public async Task UpdateForm_Preview_ShowsSectionsBeforeAndAfter_PositionsAndShifts_WithoutWriting()
    {
        var harness = new FormHarness();

        var preview = Fixtures.Json(await harness.Call("update_form", Update(
            Op("addField", ("column", "parentaccountid"), ("before", "description")),
            Op("removeControl", ("control", "footer_name")))))["preview"]!.AsObject();

        Assert.AreEqual(Expected.Preview, Without(preview, "operation", "table", "environment", "environmentType", "profile").ToJsonString(Relaxed));
        Assert.AreEqual(0, harness.Written.Count);
        Assert.IsFalse(harness.RequestNames.Contains("RetrieveProvisionedLanguages"));
    }

    [TestMethod]
    public async Task UpdateForm_Confirmed_WritesTheFormXml_AddsItToTheSolution_AndPublishes()
    {
        var harness = new FormHarness();

        var result = Fixtures.Json(await harness.PreviewAndConfirm("update_form", Update(Op("addField", ("column", "tags"), ("at", new JsonObject { ["section"] = "main", ["column"] = 2 })))));

        Assert.AreEqual("executed", (string?)result["status"]);
        StringAssert.Contains((string?)result["nextStep"], "dvt solution export", StringComparison.Ordinal);
        Assert.AreEqual("account", (string?)result["published"]);
        var written = harness.Written.Single();
        Assert.AreEqual(("systemform", FormHarness.Main), (written.LogicalName, written.Id));
        var form = FormDocument.Parse(written.GetAttributeValue<string>("formxml"));
        Assert.AreEqual(FormControlClasses.MultiSelect, form.FindControl("tags")!.Cell.Control!.ClassId);
        Assert.AreEqual("onload", (string?)form.Root.Element("events")!.Element("event")!.Attribute("name"));
        var add = harness.Single<AddSolutionComponentRequest>();
        Assert.AreEqual((FormHarness.Main, 60, "AcmeDev", false), (add.ComponentId, add.ComponentType, add.SolutionUniqueName, add.AddRequiredComponents));
        Assert.AreEqual("<importexportxml><entities><entity>account</entity></entities></importexportxml>", harness.Single<PublishXmlRequest>().ParameterXml);
        CollectionAssert.AreEqual(new[] { "RetrieveMetadataChanges", "AddSolutionComponent", "PublishXml" }, harness.RequestNames.ToArray());
    }

    [TestMethod]
    public async Task UpdateForm_Labels_PlainInTheFormsLanguage_OrPerProvisionedLanguage()
    {
        var harness = new FormHarness();

        var plain = Fixtures.Json(await harness.PreviewAndConfirm("update_form", Update(
            Op("setControl", ("control", "name"), ("label", "Name")),
            Op("setControl", ("control", "description"), ("label", new JsonObject { ["1031"] = "Beschreibung" })))));

        Assert.AreEqual("executed", (string?)plain["status"]);
        var form = FormDocument.Parse(harness.Written.Single().GetAttributeValue<string>("formxml"));
        Assert.AreEqual("Name", form.FindControl("name")!.Cell.Labels[1033]);
        Assert.AreEqual("Beschreibung", form.FindControl("description")!.Cell.Labels[1031]);
        Assert.AreEqual("mcp.customizing.languageNotProvisioned", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", new JsonObject { ["1036"] = "Nom" })))));
        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", new JsonObject { ["x"] = "Nom" })))));
        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", new JsonObject { ["1033"] = " " })))));
        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", new JsonObject { ["1033"] = 5 })))));
        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", new JsonObject())))));
        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(Op("setControl", ("control", "name"), ("label", 5)))));
    }

    [TestMethod]
    public async Task UpdateForm_EveryOperation_IsRead()
    {
        var harness = new FormHarness();

        var preview = Fixtures.Json(await harness.Call("update_form", Update(
            Op("addTab", ("name", "tab2"), ("widths", new JsonArray(40, 60)), ("after", "general")),
            Op("addTab", ("name", "tab3"), ("label", "Third"), ("before", "general")),
            Op("updateTab", ("tab", "tab3"), ("label", "3rd"), ("visible", false), ("expanded", false), ("showLabel", false)),
            Op("moveTab", ("tab", "tab3"), ("after", "tab2")),
            Op("addSection", ("name", "s2"), ("tab", "tab2"), ("columns", 2), ("tabColumn", 2), ("showLabel", false)),
            Op("addSection", ("name", "s3"), ("tab", "tab2"), ("label", "S3"), ("before", "s2")),
            Op("addSection", ("name", "s4"), ("tab", "tab2"), ("after", "s2")),
            Op("updateSection", ("section", "s3"), ("label", "Third"), ("showLabel", false), ("visible", false), ("columns", 3)),
            Op("moveSection", ("section", "s4"), ("tab", "general"), ("tabColumn", 2)),
            Op("moveSection", ("section", "s4"), ("before", "side")),
            Op("moveSection", ("section", "s4"), ("after", "side")),
            Op("addField", ("column", "emailaddress1"), ("label", "Mail"), ("at", new JsonObject { ["section"] = "s2", ["column"] = 2, ["row"] = 1 })),
            Op("addSpacer", ("after", "emailaddress11")),
            Op("addSubgrid", ("id", "Children"), ("table", "account"), ("view", FormHarness.AccountView.ToString()), ("relationship", "account_parent_account"), ("recordsPerPage", 10), ("label", "Children"), ("at", new JsonObject { ["section"] = "s3" })),
            Op("addSubgrid", ("id", "All"), ("table", "account"), ("view", FormHarness.AccountView.ToString()), ("at", new JsonObject { ["section"] = "s3" })),
            Op("moveControl", ("control", "All"), ("before", "Children")),
            Op("setControl", ("control", "Children"), ("showLabel", false), ("visible", true), ("readOnly", true), ("colSpan", 1), ("rowSpan", 1)),
            Op("removeControl", ("control", "All"), ("allowRequired", false)),
            Op("removeSection", ("section", "s4"), ("allowRequired", true)),
            Op("removeTab", ("tab", "tab3")),
            Op("removeControl", ("control", "header_revenue")))))["preview"]!.AsObject();

        CollectionAssert.AreEqual(
            new[] { "tab2_section_1", "tab2_section_2", "tab3_section_1", "s2", "s3", "s4", "header" },
            preview["sections"]!.AsArray().Select(section => (string)section!["section"]!).ToArray());
        CollectionAssert.AreEqual(
            new[] { "emailaddress11 s2 2.1", "spacer_1 s2 2.2", "Children s3 1.1" },
            preview["placed"]!.AsArray().Select(position => position!["control"] + " " + position["section"] + " " + position["column"] + "." + position["row"]).ToArray());
        Assert.AreEqual("Third", (string?)preview["sections"]![4]!["after"]![0]!.GetValue<string>()[9..14]);
        Assert.IsNull(preview["sections"]![5]!["after"]);
        Assert.IsNull(preview["sections"]![0]!["before"]);
        CollectionAssert.AreEqual(new[] { "RetrieveMetadataChanges" }, harness.RequestNames.ToArray());
        Assert.AreEqual(3, harness.Columns.Count);
    }

    [TestMethod]
    public async Task UpdateForm_RemovingTheLastControlOfARequiredColumn_IsShownOrRefused()
    {
        var harness = new FormHarness();

        var allowed = Fixtures.Json(await harness.Call("update_form", Update(Op("removeControl", ("control", "header_revenue")), Op("removeControl", ("control", "ownerid"), ("allowRequired", true)))))["preview"]!;

        Assert.AreEqual("[\"ownerid\"]", allowed["removedRequired"]!.ToJsonString());
        Assert.AreEqual("customizing.form.requiredRemoved", await Error(harness, Update(Op("removeControl", ("control", "ownerid")))));
        Assert.IsNull(Fixtures.Json(await harness.Call("update_form", Update(Op("removeControl", ("control", "footer_name")))))["preview"]!["removedRequired"]);
    }

    [TestMethod]
    public async Task UpdateForm_Columns_MustExistAndFitAForm()
    {
        var harness = new FormHarness();

        Assert.AreEqual("customizing.form.columnUnknown", await Error(harness, Update(Op("addField", ("column", "nope"), ("at", new JsonObject { ["section"] = "main" })))));
        Assert.AreEqual("customizing.form.columnNotForForm", await Error(harness, Update(Op("addField", ("column", "hidden"), ("at", new JsonObject { ["section"] = "main" })))));
        Assert.AreEqual("customizing.form.columnNotForForm", await Error(harness, Update(Op("addField", ("column", "accountid"), ("at", new JsonObject { ["section"] = "main" })))));
        Assert.AreEqual("customizing.form.columnNotForForm", await Error(harness, Update(Op("addField", ("column", "untyped"), ("at", new JsonObject { ["section"] = "main" })))));
    }

    [TestMethod]
    public async Task UpdateForm_MalformedOperations_NameTheField()
    {
        var harness = new FormHarness();

        Assert.AreEqual("mcp.tool.argumentMissing", await Error(harness, "{\"form\":\"" + MainId + "\",\"solution\":\"AcmeDev\",\"operations\":[]}"));
        Assert.AreEqual("mcp.tool.argumentMissing", await Error(harness, "{\"form\":\"" + MainId + "\",\"solution\":\"AcmeDev\"}"));
        var unknown = Fixtures.Json(await harness.Call("update_form", Update(Op("addTab", ("name", "x")), Op("explode"))));
        StringAssert.Contains((string?)unknown["error"]!["message"], "operations[1].op", StringComparison.Ordinal);
        var missing = Fixtures.Json(await harness.Call("update_form", Update(Op("moveControl"))));
        StringAssert.Contains((string?)missing["error"]!["message"], "operations[0].control", StringComparison.Ordinal);
        foreach (var bad in new[]
        {
            Op("moveControl", ("control", 5)),
            Op("moveControl", ("control", " ")),
            Op("moveControl", ("control", "name"), ("before", "code"), ("after", "code")),
            Op("moveControl", ("control", "name"), ("after", "code"), ("at", new JsonObject { ["section"] = "main" })),
            Op("moveControl", ("control", "name"), ("at", "main")),
            Op("moveControl", ("control", "name"), ("at", new JsonObject { ["section"] = "main", ["column"] = "2" })),
            Op("moveControl", ("control", "name"), ("at", new JsonObject { ["section"] = "main", ["column"] = 2.5 })),
            Op("removeControl", ("control", "name"), ("allowRequired", "yes")),
            Op("addTab", ("name", "t"), ("widths", "100")),
            Op("addTab", ("name", "t"), ("widths", new JsonArray("100"))),
            Op("addSubgrid", ("id", "g"), ("table", "account"), ("view", "nope")),
            Op("addSubgrid", ("id", "g"), ("table", "account"), ("view", FormHarness.AccountView.ToString()), ("recordsPerPage", 0)),
            Op("addSubgrid", ("id", "g"), ("table", "account"), ("view", FormHarness.AccountView.ToString()), ("recordsPerPage", 251)),
        })
        {
            Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, Update(bad)), bad.ToJsonString());
        }

        Assert.AreEqual("mcp.tool.argumentInvalid", await Error(harness, "{\"form\":\"" + MainId + "\",\"solution\":\"AcmeDev\",\"operations\":[5]}"));
    }

    [TestMethod]
    public async Task UpdateForm_Subgrid_NeedsAViewOfItsTable()
    {
        var harness = new FormHarness();

        var error = Fixtures.Json(await harness.Call("update_form", Update(Op("addSubgrid", ("id", "g"), ("table", "account"), ("view", FormHarness.ContactView.ToString()), ("at", new JsonObject { ["section"] = "main" })))));

        Assert.AreEqual("mcp.customizing.form.viewOtherTable", (string?)error["error"]!["code"]);
        StringAssert.Contains((string?)error["error"]!["message"], "Active Contacts belongs to the table contact, not to account", StringComparison.Ordinal);
        var preview = Fixtures.Json(await harness.Call("update_form", Update(Op("addSubgrid", ("id", "g"), ("table", "ACCOUNT"), ("view", FormHarness.AccountView.ToString()), ("at", new JsonObject { ["section"] = "main" })))));
        Assert.AreEqual("confirmationRequired", (string?)preview["status"]);
    }

    [TestMethod]
    public async Task UpdateForm_Refusals()
    {
        Assert.AreEqual("mcp.customizing.form.typeNotEditable", await Error(new FormHarness(), Update(Op("removeControl", ("control", "name"))).Replace(MainId, "00000000-0000-0000-0000-0000000000f2", StringComparison.Ordinal)));
        Assert.AreEqual("mcp.customizing.form.notCustomizable", await Error(new FormHarness(), Update(Op("removeControl", ("control", "name"))).Replace(MainId, "00000000-0000-0000-0000-0000000000f3", StringComparison.Ordinal)));
        Assert.AreEqual("mcp.tool.unknown", await Error(new FormHarness(EnvironmentType.Test), Update(Op("removeControl", ("control", "name")))));
        Assert.AreEqual("customizing.form.controlUnknown", await Error(new FormHarness(), Update(Op("removeControl", ("control", "nope")))));
    }

    [TestMethod]
    public async Task DescribeForm_RowSpansDroppedCells_NoHeader_AndATableWithoutMetadata()
    {
        var harness = new FormHarness();
        var id = Guid.NewGuid();
        harness.Records[id] = FormHarness.FormRow(id, "Contact", 2, Expected.Spans);
        harness.Records[id]["objecttypecode"] = "contact";

        var result = Fixtures.Json(await harness.Call("describe_form", "{\"form\":\"" + id + "\"}"));

        Assert.AreEqual(Expected.SpansCells, result["tabs"]![0]!["sections"]!.ToJsonString(Relaxed));
        Assert.IsNull(result["header"]);
        Assert.IsNull(result["footer"]);
        CollectionAssert.AreEqual(
            new[] { "customizing.form.cellDropped", "customizing.form.columnUnknown", "customizing.form.columnUnknown", "customizing.form.columnUnknown", "customizing.form.columnUnknown", "customizing.form.columnUnknown" },
            result["problems"]!.AsArray().Select(problem => (string)problem!["code"]!).ToArray());
    }

    [TestMethod]
    public async Task DescribeForm_WithoutFormXml_IsAFormWithoutTabs()
    {
        var harness = new FormHarness();
        harness.Records[FormHarness.Main]["formxml"] = null;

        var result = Fixtures.Json(await harness.Call("describe_form", "{\"form\":\"" + MainId + "\"}"));

        Assert.AreEqual("[]", result["tabs"]!.ToJsonString());
    }

    [TestMethod]
    public async Task DeniedTables_AreRefused_ForTheFormAndForSubgrids()
    {
        var harness = new FormHarness(access: new D365Tools.Mcp.Safeguards.AccessPolicy([], ["contact"], []));
        harness.Records[FormHarness.Card]["objecttypecode"] = "contact";

        Assert.AreEqual("mcp.access.tableDenied", Fixtures.ErrorCode(await harness.Call("describe_form", "{\"form\":\"" + FormHarness.Card + "\"}")));
        Assert.AreEqual(
            "mcp.access.tableDenied",
            Fixtures.ErrorCode(await harness.Call("update_form", Update(Op("addSubgrid", ("id", "Kids"), ("table", "contact"), ("view", FormHarness.ContactView.ToString()), ("at", new JsonObject { ["section"] = "main" }))))));
        Assert.IsFalse(harness.Columns.Any(columns => columns.Columns.Contains("returnedtypecode")));
    }

    [TestMethod]
    public async Task UpdateForm_WithoutProblems_HasNoWarnings_AndWritesBracedIds()
    {
        var harness = new FormHarness();
        harness.Records[FormHarness.Main]["formxml"] = FormHarness.Form.Replace("datafieldname=\"unknowncolumn\"", "datafieldname=\"name\"", StringComparison.Ordinal);

        var preview = Fixtures.Json(await harness.Call("update_form", Update(Op("addSpacer", ("at", new JsonObject { ["section"] = "main" })))))["preview"]!;
        Assert.IsNull(preview["warnings"]);

        await harness.PreviewAndConfirm("update_form", Update(Op("addSpacer", ("at", new JsonObject { ["section"] = "main" }))));
        var cell = FormDocument.Parse(harness.Written.Single().GetAttributeValue<string>("formxml")).FindControl("spacer_1")!.Cell;
        StringAssert.Matches(cell.Id, new System.Text.RegularExpressions.Regex("^\\{[0-9a-f-]{36}\\}$"));
    }

    [TestMethod]
    public async Task UpdateForm_IntoTheHeader_HasNoTab_AndNullFieldsAreAbsent()
    {
        var harness = new FormHarness();

        var preview = Fixtures.Json(await harness.Call("update_form", Update(Op("moveControl", ("control", "description"), ("after", "header_revenue"), ("before", null)))))["preview"]!;

        Assert.AreEqual("[{\"control\":\"description\",\"section\":\"header\",\"column\":2,\"row\":1}]", preview["placed"]!.ToJsonString());
        Assert.IsNull(preview["shifted"]);
    }

    [TestMethod]
    public void FormTypes_NamesAndCodes()
    {
        var names = new[] { "dashboard", "appointmentBook", "main", "miniCampaignBO", "preview", "mobileExpress", "quickView", "quickCreate", "dialog", "taskFlow", "interactionCentricDashboard", "card", "mainInteractionCentric", "contextualDashboard" };
        CollectionAssert.AreEqual(Enumerable.Range(0, 14).Select(code => (int?)code).ToArray(), names.Select(FormTypes.Code).ToArray());
        CollectionAssert.AreEqual(new int?[] { 100, 101, 102, 103 }, new[] { "other", "mainBackup", "appointmentBookBackup", "powerBIDashboard" }.Select(FormTypes.Code).ToArray());
        Assert.AreEqual(("quickCreate", "quickView", "powerBIDashboard", "42"), (FormTypes.Name(7), FormTypes.Name(6), FormTypes.Name(103), FormTypes.Name(42)));
        Assert.AreEqual((0, (int?)null), (FormTypes.Code("dashboard"), FormTypes.Code("Main")));
        Assert.IsTrue(FormTypes.IsEditable(2) && FormTypes.IsEditable(6) && FormTypes.IsEditable(7));
        Assert.IsFalse(FormTypes.IsEditable(11) || FormTypes.IsEditable(12) || FormTypes.IsEditable(0));
    }

    [TestMethod]
    public void FormRecord_FromASparseRow_HasTheDefaults()
    {
        var id = Guid.NewGuid();

        var form = FormRecord.From(new Entity("systemform") { ["formid"] = id });

        Assert.AreEqual((id, string.Empty, 0, string.Empty, true, true, false, false), (form.Id, form.Name, form.Type, form.Table, form.Active, form.Customizable, form.IsDefault, form.Managed));
        Assert.AreEqual("{\"id\":\"" + id + "\",\"name\":\"\",\"type\":\"dashboard\",\"isDefault\":false,\"state\":\"active\",\"managed\":false,\"customizable\":true}", form.Summary().ToJsonString());
        Assert.AreEqual(id, FormRecord.From(new Entity("systemform", id)).Id);
    }

    [TestMethod]
    public void FormSupport_MapsColumns()
    {
        var harness = new FormHarness();
        var columns = harness.Attributes.Select(FormSupport.Column).ToDictionary(column => column.Name);

        Assert.AreEqual(("String", "Text", true, true, "Account Name"), (columns["name"].Type, columns["name"].Format, columns["name"].Required, columns["name"].ValidForForm, columns["name"].Labels[1033]));
        Assert.AreEqual(("Integer", "TimeZone"), (columns["timezoneruleversionnumber"].Type, columns["timezoneruleversionnumber"].Format));
        Assert.AreEqual(("Owner", true), (columns["ownerid"].Type, columns["ownerid"].Required));
        Assert.AreEqual(("MultiSelectPicklist", (string?)null, false), (columns["tags"].Type, columns["tags"].Format, columns["tags"].Required));
        Assert.AreEqual((false, false), (columns["industrycode"].Required, columns["hidden"].ValidForForm));
        Assert.AreEqual((string.Empty, 0), (columns["untyped"].Type, columns["untyped"].Labels.Count));
        CollectionAssert.AreEquivalent(new[] { "name", "ownerid" }, FormSupport.Required(columns).ToArray());
        var request = FormSupport.ColumnsRequest("Account");
        Assert.AreEqual("account", request.Query.Criteria.Conditions.Single().Value);
        CollectionAssert.AreEqual(
            new[] { "LogicalName", "AttributeType", "AttributeTypeName", "RequiredLevel", "IsValidForForm", "DisplayName", "Format" },
            request.Query.AttributeQuery.Properties.PropertyNames.ToArray());
    }

    private static class Expected
    {
        public const string Spans =
            "<form><tabs><tab name=\"t\"><columns><column><sections>"
            + "<section name=\"grid\" columns=\"2\"><rows>"
            + "<row><cell id=\"a\" colspan=\"2\"><control id=\"fullname\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"fullname\" /></cell></row>"
            + "<row><cell id=\"b\" rowspan=\"2\"><control id=\"notes\" classid=\"{E0DECE4B-6FC8-4A8F-A065-082708572369}\" datafieldname=\"notes\" /></cell><cell id=\"c\"><control id=\"phone\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"phone\" /></cell></row>"
            + "<row><cell id=\"d\"><control id=\"fax\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"fax\" /></cell></row>"
            + "</rows></section>"
            + "<section name=\"cols\"><rows><row><cell id=\"e\" /><cell id=\"f\" rowspan=\"2\"><control id=\"other\" /></cell></row><row><cell id=\"g\" /><cell id=\"h\"><control id=\"lost\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"lost\" /></cell></row></rows></section>"
            + "</sections></column></columns></tab></tabs></form>";

        public const string SpansCells =
            """
            [{"name":"grid","tabColumn":1,"layout":"table","columns":2,"cells":[{"control":"fullname","kind":"field","field":"fullname","column":1,"row":1,"colSpan":2},{"control":"notes","kind":"field","field":"notes","column":1,"row":2,"rowSpan":2},{"control":"phone","kind":"field","field":"phone","column":2,"row":2},{"control":"fax","kind":"field","field":"fax","column":2,"row":3}]},{"name":"cols","tabColumn":1,"layout":"columns","columns":2,"cells":[{"control":"other","kind":"other","column":2,"row":1},{"control":"lost","kind":"field","field":"lost","state":"dropped"}]}]
            """;

        public const string Describe =
            """
            {"id":"00000000-0000-0000-0000-0000000000f1","name":"Information","type":"main","isDefault":true,"state":"active","managed":false,"customizable":true,"description":"The main form","table":"account","header":[{"control":"header_revenue","kind":"field","field":"revenue","column":1,"row":1}],"tabs":[{"name":"general","label":"General","columns":["50%","50%"],"sections":[{"name":"main","label":"Main","tabColumn":1,"layout":"columns","columns":2,"cells":[{"control":"name","kind":"field","field":"name","label":"Account Name","column":1,"row":1,"required":true},{"control":"emailaddress1","kind":"field","field":"emailaddress1","column":2,"row":1,"readOnly":true},{"control":"description","kind":"field","field":"description","column":1,"row":2,"showLabel":false},{"control":"numberofemployees","kind":"field","field":"numberofemployees","state":"hidden"}]},{"name":"side","label":"Side","tabColumn":2,"visible":false,"showLabel":false,"layout":"table","columns":2,"cells":[{"control":"ownerid","kind":"field","field":"ownerid","column":1,"row":1,"colSpan":2,"required":true},{"control":"Contacts","kind":"subgrid","column":1,"row":2},{"control":"(spacer)","kind":"spacer","column":2,"row":2}]}]},{"name":"more","visible":false,"expanded":false,"showLabel":false,"columns":["100%"],"sections":[{"name":"extra","tabColumn":1,"layout":"columns","columns":1,"cells":[{"control":"unknowncolumn","kind":"field","field":"unknowncolumn","column":1,"row":1}]}]}],"footer":[{"control":"footer_name","kind":"field","field":"name","column":1,"row":1,"required":true}],"map":"Header: header_revenue\nTab \"General\" (general) [50% | 50%]\n  Column 1 (50%)\n    Section \"Main\" (main), columns layout, 2 columns\n    +------------------------+------------------------+\n    | name*                  | emailaddress1 (ro)     |\n    | description            |                        |\n    +------------------------+------------------------+\n    Not shown: numberofemployees (hidden)\n  Column 2 (50%)\n    Section \"Side\" (side), table layout, 2 columns (hidden)\n    +------------------------+------------------------+\n    | ownerid*                                        |\n    | [subgrid] Contacts     | (spacer)               |\n    +------------------------+------------------------+\nTab \"\" (more) [100%] (hidden)\n  Column 1 (100%)\n    Section \"\" (extra), columns layout, 1 column\n    +------------------------+\n    | unknowncolumn          |\n    +------------------------+\nFooter: footer_name*","problems":[{"code":"customizing.form.columnUnknown","message":"The table account has no column unknowncolumn. (customizing.form.columnUnknown)"}]}
            """;

        public const string Preview =
            """
            {"form":{"id":"00000000-0000-0000-0000-0000000000f1","name":"Information","type":"main"},"solution":"AcmeDev","sections":[{"section":"main","before":["Section \"Main\" (main), columns layout, 2 columns","+------------------------+------------------------+","| name*                  | emailaddress1 (ro)     |","| description            |                        |","+------------------------+------------------------+","Not shown: numberofemployees (hidden)"],"after":["Section \"Main\" (main), columns layout, 2 columns","+------------------------+------------------------+","| name*                  | emailaddress1 (ro)     |","| parentaccountid        |                        |","| description            |                        |","+------------------------+------------------------+","Not shown: numberofemployees (hidden)"]},{"section":"footer","before":["Footer, columns layout, 1 column","+------------------------+","| footer_name*           |","+------------------------+"],"after":["Footer, columns layout, 0 columns","(empty)"]}],"placed":[{"control":"parentaccountid","tab":"general","section":"main","column":1,"row":2}],"shifted":[{"control":"description","section":"main","from":"1.2","to":"1.3"}],"warnings":[{"code":"customizing.form.columnUnknown","message":"The table account has no column unknowncolumn. (customizing.form.columnUnknown)"}]}
            """;
    }
}
