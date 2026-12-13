// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class CustomizingReadToolsTests
{
    private static readonly string[] ReadTools = ["describe_form", "describe_labels", "describe_view", "list_forms", "list_views", "ribbon_export"];
    private static readonly string[] WriteTools = ["create_view", "delete_view", "ribbon_import", "set_default_view", "set_external_values", "set_labels", "update_form", "update_view"];

    [TestMethod]
    public void Toolset_OffersAllToolsForDev_AndOnlyReadToolsElsewhereOrWithoutWrite()
    {
        CollectionAssert.AreEqual(ReadTools.Concat(WriteTools).Order().ToArray(), new CustomizingHarness().Dispatcher.List().Tools.Select(tool => tool.Name).ToArray());
        CollectionAssert.AreEqual(ReadTools, new CustomizingHarness(EnvironmentType.Test).Dispatcher.List().Tools.Select(tool => tool.Name).ToArray());
        CollectionAssert.AreEqual(ReadTools, new CustomizingHarness(allowWrite: false).Dispatcher.List().Tools.Select(tool => tool.Name).ToArray());
        var import = new CustomizingHarness().Dispatcher.List().Tools.Single(tool => tool.Name == "ribbon_import");
        Assert.IsTrue(import.Annotations!.DestructiveHint);
    }

    [TestMethod]
    public async Task DescribeLabels_Column_ReturnsAllLanguagesOptionsAndExternalValues()
    {
        var harness = new CustomizingHarness();

        var result = await harness.Call("describe_labels", """{"table":"account","column":"industrycode"}""");

        Assert.AreEqual(
            "{\"table\":\"account\",\"column\":\"industrycode\",\"displayName\":{\"1031\":\"Branche\",\"1033\":\"Industry\"},\"description\":{\"1033\":\"Kind of business\"},"
            + "\"languages\":[1031,1033],\"options\":[{\"value\":1,\"label\":{\"1031\":\"Handel\",\"1033\":\"Retail\"},\"description\":{\"1033\":\"Shops\"},\"externalValue\":\"R\"},"
            + "{\"value\":2,\"label\":{\"1033\":\"Services\"}}]}",
            Fixtures.Text(result));
        var attribute = harness.Single<RetrieveAttributeRequest>();
        Assert.AreEqual(("account", "industrycode", true), (attribute.EntityLogicalName, attribute.LogicalName, attribute.RetrieveAsIfPublished));
        var entry = harness.Audit.Entries.Single();
        Assert.AreEqual(("account", 2, false), (entry.Table, entry.Rows, entry.Truncated));
    }

    [TestMethod]
    public async Task DescribeLabels_ColumnWithGlobalChoice_NamesIt_AndTextColumnHasNoOptions()
    {
        var harness = new CustomizingHarness { Attribute = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = CustomizingHarness.GlobalChoice() } };

        var global = Fixtures.Json(await harness.Call("describe_labels", """{"table":"account","column":"industrycode"}"""));
        harness.Attribute = new StringAttributeMetadata { LogicalName = "name" };
        var text = Fixtures.Json(await harness.Call("describe_labels", """{"table":"account","column":"name"}"""));

        Assert.AreEqual("acme_priority", (string?)global["optionSet"]);
        Assert.AreEqual("{}", global["displayName"]!.ToJsonString());
        Assert.IsNull(text["optionSet"]);
        Assert.AreEqual("[]", text["options"]!.ToJsonString());
    }

    [TestMethod]
    public async Task DescribeLabels_GlobalChoice_ReadsTheOptionSet()
    {
        var harness = new CustomizingHarness();

        var result = Fixtures.Json(await harness.Call("describe_labels", """{"optionSet":"acme_priority"}"""));

        Assert.AreEqual("{\"optionSet\":\"acme_priority\",\"languages\":[1031,1033],\"options\":[{\"value\":100000000,\"label\":{\"1033\":\"Low\"}}]}", result.ToJsonString());
        Assert.AreEqual(("acme_priority", true), (harness.Single<RetrieveOptionSetRequest>().Name, harness.Single<RetrieveOptionSetRequest>().RetrieveAsIfPublished));
    }

    [TestMethod]
    [DataRow("""{"optionSet":"acme_priority","table":"account"}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"optionSet":"acme_priority","column":"x"}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","column":"qqqqqqqqqqqq"}""", "mcp.metadata.columnUnknown")]
    [DataRow("""{"table":"email","column":"subject"}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","column":"x_secret"}""", "mcp.access.columnDenied")]
    public async Task DescribeLabels_BadArguments_Fail(string args, string code) =>
        Assert.AreEqual(code, Fixtures.ErrorCode(await new CustomizingHarness().Call("describe_labels", args)));

    [TestMethod]
    public async Task DescribeLabels_UnknownGlobalChoice_Fails()
    {
        var harness = new CustomizingHarness { Global = null! };

        Assert.AreEqual("mcp.metadata.choiceSetUnknown", Fixtures.ErrorCode(await harness.Call("describe_labels", """{"optionSet":"acme_priority"}""")));
    }

    [TestMethod]
    public async Task DescribeLabels_IsCutToTheBudget()
    {
        var options = Enumerable.Range(1, 80).Select(value => new OptionMetadata(CustomizingHarness.Label(("Option with a rather long label " + value, 1033)), value)).ToList();
        var harness = new CustomizingHarness(budget: 1000) { Attribute = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = new OptionSetMetadata(new OptionMetadataCollection(options)) } };

        var result = await harness.Call("describe_labels", """{"table":"account","column":"industrycode"}""");

        Assert.IsTrue(Fixtures.Text(result).Length <= 1000);
        Assert.IsTrue((bool)Fixtures.Json(result)["truncated"]!);
        Assert.IsTrue(harness.Audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task RibbonExport_ReturnsTheRibbonOfTheSolution_InOneRoundtrip()
    {
        var harness = new CustomizingHarness();

        var result = Fixtures.Json(await harness.Call("ribbon_export", """{"table":"account","solution":"AcmeDev"}"""));

        Assert.AreEqual(("account", "AcmeDev"), ((string?)result["table"], (string?)result["solution"]));
        StringAssert.StartsWith((string?)result["ribbonDiffXml"], "<RibbonDiffXml>");
        var export = harness.Single<ExportSolutionRequest>();
        Assert.AreEqual(("AcmeDev", false), (export.SolutionName, export.Managed));
        Assert.AreEqual(1, harness.Requests.Count);
        Assert.AreEqual(3, result.Count);
    }

    [TestMethod]
    public async Task RibbonExport_WithMergedCommands_AddsThem()
    {
        var harness = new CustomizingHarness();

        var result = Fixtures.Json(await harness.Call("ribbon_export", """{"table":"account","solution":"AcmeDev","includeMergedCommands":true}"""));

        Assert.AreEqual("[\"Mscrm.SavePrimary\"]", result["mergedCommands"]!.ToJsonString());
        Assert.IsNull(result["truncated"]);
        Assert.AreEqual((1, false), (harness.Audit.Entries.Single().Rows, harness.Audit.Entries.Single().Truncated));
        var ribbon = harness.Single<RetrieveEntityRibbonRequest>();
        Assert.AreEqual(("account", RibbonLocationFilters.All), (ribbon.EntityName, ribbon.RibbonLocationFilter));
    }

    [TestMethod]
    public async Task RibbonExport_ManyMergedCommands_AreCutToTheBudget()
    {
        var commands = string.Concat(Enumerable.Range(1, 100).Select(index => "<CommandDefinition Id=\"Mscrm.Some.Rather.Long.Command.Name." + index + "\" />"));
        var harness = new CustomizingHarness(budget: 1500) { MergedRibbon = "<RibbonDiffXml><CommandDefinitions>" + commands + "</CommandDefinitions></RibbonDiffXml>" };

        var result = Fixtures.Json(await harness.Call("ribbon_export", """{"table":"account","solution":"AcmeDev","includeMergedCommands":true}"""));

        var taken = result["mergedCommands"]!.AsArray().Count;
        Assert.IsTrue(taken is > 0 and < 100, taken.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsTrue((bool)result["truncated"]!);
        Assert.AreEqual((taken, true), (harness.Audit.Entries.Single().Rows, harness.Audit.Entries.Single().Truncated));
    }

    [TestMethod]
    public async Task RibbonExport_LargerThanTheBudget_Fails()
    {
        var harness = new CustomizingHarness(budget: 1000);
        harness.Exported = CustomizingHarness.Zip(
            "solution.xml", "<ImportExportXml />",
            "customizations.xml", "<ImportExportXml><Entities><Entity><Name>account</Name><RibbonDiffXml><LocLabels>" + new string('x', 1000) + "</LocLabels></RibbonDiffXml></Entity></Entities></ImportExportXml>",
            "[Content_Types].xml", "<Types />");

        var result = Fixtures.Json(await harness.Call("ribbon_export", """{"table":"account","solution":"AcmeDev"}"""));

        Assert.AreEqual("mcp.customizing.responseTooLarge", (string?)result["error"]!["code"]);
        StringAssert.Contains((string?)result["error"]!["message"], "budget of 1000");
    }

    [TestMethod]
    public async Task RibbonExport_TableNotInSolution_Fails()
    {
        var harness = new CustomizingHarness();

        Assert.AreEqual("customizing.solution.componentMissing", Fixtures.ErrorCode(await harness.Call("ribbon_export", """{"table":"contact","solution":"AcmeDev"}""")));
        StringAssert.Contains(Fixtures.Text(await harness.Call("ribbon_export", """{"table":"contact","solution":"AcmeDev"}""")), "The component contact is not part of the solution AcmeDev.");
    }

    [TestMethod]
    public void Settings_ParseTheCustomizingToolset() =>
        CollectionAssert.AreEquivalent(
            new[] { Toolset.Customizing, Toolset.Dev },
            new List<Toolset>(D365Tools.Mcp.Configuration.SettingsParser.Parse(["--profile", "dev", "--toolsets", "customizing,dev"], new D365Tools.Connection.Platform.ProcessEnvironmentVariables(_ => null)).Toolsets));
}
