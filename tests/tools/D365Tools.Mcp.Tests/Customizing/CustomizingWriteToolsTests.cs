// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Customizing;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class CustomizingWriteToolsTests
{
    private static readonly string RibbonArgs =
        new JsonObject { ["table"] = "account", ["solution"] = "AcmeDev", ["ribbonDiffXml"] = CustomizingHarness.Ribbon }.ToJsonString();

    private static string Labels(OrganizationRequest request, string parameter) =>
        string.Join(",", ((Label)request[parameter]).LocalizedLabels.Select(label => label.LanguageCode + "=" + label.Label));

    [TestMethod]
    public async Task RibbonImport_Preview_ChecksAndSummarizes_WithoutWriting()
    {
        var harness = new CustomizingHarness();

        var preview = Fixtures.Json(await harness.Call("ribbon_import", RibbonArgs))["preview"]!.AsObject();

        Assert.AreEqual(
            "{\"operation\":\"ribbon_import\",\"table\":\"account\",\"solution\":\"AcmeDev\",\"customActions\":1,\"hideCustomActions\":0,\"commands\":[\"acme.hello.Command\"],"
            + "\"rules\":0,\"labels\":0,\"webResources\":[\"acme_/hello.js\",\"acme_/icon.svg\"],\"environment\":\"contoso.example.invalid\",\"environmentType\":\"dev\",\"profile\":\"dev\"}",
            preview.ToJsonString());
        CollectionAssert.AreEqual(new[] { "RetrieveEntityRibbon" }, harness.RequestNames.ToArray());
        var query = (QueryExpression)harness.Queries.Single();
        Assert.AreEqual(("webresource", 2), (query.EntityName, query.TopCount));
        CollectionAssert.AreEqual(new[] { "name" }, query.ColumnSet.Columns.ToArray());
        Assert.AreEqual(("name", ConditionOperator.In), (query.Criteria.Conditions.Single().AttributeName, query.Criteria.Conditions.Single().Operator));
        CollectionAssert.AreEqual(new object[] { "acme_/hello.js", "acme_/icon.svg" }, query.Criteria.Conditions.Single().Values.ToArray());
        Assert.AreEqual(WriteAudit.Preview, harness.Audit.Entries.Single().Stage);
    }

    [TestMethod]
    public async Task RibbonImport_Confirmed_PublishesExportsImportsMinimalZipAndPublishes()
    {
        var harness = new CustomizingHarness();

        var result = Fixtures.Json(await harness.PreviewAndConfirm("ribbon_import", RibbonArgs));

        Assert.AreEqual("executed", (string?)result["status"]);
        Assert.AreEqual("account", (string?)result["published"]);
        StringAssert.Contains((string?)result["nextStep"], "dvt solution export");
        Assert.IsNull(result["id"]);
        CollectionAssert.AreEqual(
            new[] { "RetrieveEntityRibbon", "PublishXml", "ExportSolution", "ImportSolution", "PublishXml" },
            harness.RequestNames.ToArray());
        var publish = harness.Requests.OfType<PublishXmlRequest>().ToList();
        Assert.AreEqual("<importexportxml><entities><entity>account</entity></entities></importexportxml>", publish[0].ParameterXml);
        Assert.AreEqual(publish[0].ParameterXml, publish[1].ParameterXml);
        var import = harness.Single<ImportSolutionRequest>();
        Assert.IsTrue(import.OverwriteUnmanagedCustomizations);
        Assert.IsFalse(import.PublishWorkflows);
        Assert.AreNotEqual(Guid.Empty, import.ImportJobId);
        var customizations = XElement.Parse(CustomizingHarness.Part(import.CustomizationFile, "customizations.xml"));
        Assert.IsFalse(customizations.Descendants("attribute").Any());
        Assert.IsFalse(customizations.Descendants("FormXml").Any());
        StringAssert.Contains(customizations.ToString(), "acme.hello.Button");
        var audit = harness.Audit.Entries[^1];
        Assert.AreEqual(("ribbon_import", "account", WriteAudit.Execute, WriteTool.ByToken, null), (audit.Operation, audit.Table, audit.Stage, audit.Confirmation, audit.RecordId));
    }

    [TestMethod]
    [DataRow("acme_/icon.svg", "customizing.ribbon.webResourceUnknown")]
    [DataRow(null, "customizing.ribbon.commandUnknown")]
    public async Task RibbonImport_UnknownReferences_Fail(string? missingWebResource, string code)
    {
        var harness = new CustomizingHarness();
        if (missingWebResource is null)
        {
            harness.MergedRibbon = "<RibbonDiffXml />";
        }
        else
        {
            harness.WebResources.Remove(missingWebResource);
        }

        var args = missingWebResource is null ? RibbonArgs.Replace("acme.hello.Command\\u0022 Image", "Mscrm.Missing\\u0022 Image", StringComparison.Ordinal) : RibbonArgs;

        Assert.AreEqual(code, Fixtures.ErrorCode(await harness.Call("ribbon_import", args)));
    }

    [TestMethod]
    public async Task RibbonImport_WithoutWebResources_DoesNotQuery()
    {
        var harness = new CustomizingHarness();
        var ribbon = CustomizingHarness.Ribbon.Replace(" Image16by16=\"$webresource:acme_/icon.svg\"", string.Empty, StringComparison.Ordinal)
            .Replace("<Actions><JavaScriptFunction FunctionName=\"hello\" Library=\"$webresource:acme_/hello.js\" /></Actions>", "<Actions />", StringComparison.Ordinal);
        var args = new JsonObject { ["table"] = "account", ["solution"] = "AcmeDev", ["ribbonDiffXml"] = ribbon }.ToJsonString();

        var preview = Fixtures.Json(await harness.Call("ribbon_import", args));

        Assert.AreEqual("[]", preview["preview"]!["webResources"]!.ToJsonString());
        Assert.AreEqual(0, harness.Queries.Count);
    }

    [TestMethod]
    public async Task RibbonImport_InvalidXml_Fails() =>
        Assert.AreEqual("customizing.ribbon.xmlInvalid", Fixtures.ErrorCode(await new CustomizingHarness().Call("ribbon_import", """{"table":"account","solution":"AcmeDev","ribbonDiffXml":"<x"}""")));

    [TestMethod]
    public async Task WriteTool_OnNonDevProfile_IsRefusedAtCallTime()
    {
        var service = Fixtures.Service();
        var settings = Fixtures.Settings() with { AllowWrite = true };
        var reader = new OrganizationServiceReader(service);
        var context = new ToolContext(
            reader,
            settings,
            "test",
            new ConnectionCapabilities(EnvironmentType.Test, CanWrite: true),
            new RecordFormatter(settings.Access),
            Fixtures.SnapshotMetadata(),
            new WriteAccess(reader, Fixtures.Writes(settings), NoConfirmationChannel.Instance, new WriteAudit()));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new SetLabelsTool().ExecuteAsync(new ToolArguments(Fixtures.Args("{}")), context, CancellationToken.None));

        Assert.AreEqual("mcp.customizing.devOnly", error.ErrorCode);
        Assert.AreEqual(0, reader.Roundtrips);
    }

    [TestMethod]
    public async Task OrganizationServiceReader_RefusesWritesOnTheReadPath()
    {
        var reader = new OrganizationServiceReader(Fixtures.Service());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => reader.ExecuteReadAsync(new ImportSolutionRequest(), CancellationToken.None));
        Assert.AreEqual(0, reader.Roundtrips);
    }

    [TestMethod]
    public async Task SetLabels_Column_PreviewsAndSendsTheFullLabelSets()
    {
        var harness = new CustomizingHarness();
        const string args = """{"table":"account","column":"industrycode","displayName":{"1031":"Wirtschaftszweig"},"description":{"1031":"Art"},"options":[{"value":2,"label":{"1031":"Dienste"},"description":{"1033":"Help"}}],"solution":"AcmeDev"}""";

        var preview = Fixtures.Json(await harness.Call("set_labels", args))["preview"]!.AsObject();
        Assert.AreEqual(
            "{\"operation\":\"set_labels\",\"table\":\"account\",\"column\":\"industrycode\",\"displayName\":{\"1031\":{\"current\":\"Branche\",\"new\":\"Wirtschaftszweig\"}},"
            + "\"description\":{\"1031\":{\"new\":\"Art\"}},\"options\":[{\"value\":2,\"label\":{\"1031\":{\"new\":\"Dienste\"}},\"description\":{\"1033\":{\"new\":\"Help\"}}}],"
            + "\"environment\":\"contoso.example.invalid\",\"environmentType\":\"dev\",\"profile\":\"dev\"}",
            preview.ToJsonString());

        var result = Fixtures.Json(await harness.PreviewAndConfirm("set_labels", args));

        Assert.AreEqual("executed", (string?)result["status"]);
        CollectionAssert.AreEqual(
            new[] { "RetrieveProvisionedLanguages", "RetrieveAttribute", "RetrieveAttribute", "UpdateAttribute", "UpdateOptionValue", "PublishXml" },
            harness.RequestNames.ToArray());
        var update = harness.Single<UpdateAttributeRequest>();
        Assert.AreEqual(("account", true, "AcmeDev"), (update.EntityName, update.MergeLabels, update.SolutionUniqueName));
        Assert.AreEqual("1031=Wirtschaftszweig,1033=Industry", string.Join(",", update.Attribute.DisplayName.LocalizedLabels.Select(label => label.LanguageCode + "=" + label.Label)));
        Assert.AreEqual("1031=Art,1033=Kind of business", string.Join(",", update.Attribute.Description.LocalizedLabels.Select(label => label.LanguageCode + "=" + label.Label)));
        var option = harness.Single<UpdateOptionValueRequest>();
        Assert.AreEqual(("account", "industrycode", null, 2, true, "AcmeDev"), (option.EntityLogicalName, option.AttributeLogicalName, option.OptionSetName, option.Value, option.MergeLabels, option.SolutionUniqueName));
        Assert.AreEqual("1031=Dienste,1033=Services", Labels(option, "Label"));
        Assert.AreEqual("1033=Help", Labels(option, "Description"));
        Assert.AreEqual("<importexportxml><entities><entity>account</entity></entities></importexportxml>", harness.Single<PublishXmlRequest>().ParameterXml);
        CollectionAssert.AreEqual(new[] { "industrycode" }, harness.Audit.Entries[^1].Columns!.ToArray());
    }

    [TestMethod]
    public async Task SetLabels_DisplayNameOnly_SendsNoOptionChange_AndNoSolution()
    {
        var harness = new CustomizingHarness();

        var preview = Fixtures.Json(await harness.Call("set_labels", """{"table":"account","column":"industrycode","displayName":{"1033":"Sector"}}"""))["preview"]!.AsObject();
        Assert.IsFalse(preview.ContainsKey("options"));
        await harness.PreviewAndConfirm("set_labels", """{"table":"account","column":"industrycode","displayName":{"1033":"Sector"}}""");

        CollectionAssert.AreEqual(new[] { "RetrieveProvisionedLanguages", "RetrieveAttribute", "UpdateAttribute", "PublishXml" }, harness.RequestNames.ToArray());
        Assert.IsNull(harness.Single<UpdateAttributeRequest>().SolutionUniqueName);
        Assert.AreEqual("Kind of business", harness.Single<UpdateAttributeRequest>().Attribute.Description.LocalizedLabels.Single().Label);
    }

    [TestMethod]
    public async Task SetLabels_GlobalChoiceOptions_GoToTheChoice()
    {
        var harness = new CustomizingHarness();
        const string args = """{"optionSet":"acme_priority","options":[{"value":100000000,"label":{"1031":"Niedrig"}}]}""";

        var preview = Fixtures.Json(await harness.Call("set_labels", args))["preview"]!.AsObject();
        Assert.AreEqual("acme_priority", (string?)preview["optionSet"]);
        Assert.IsNull(preview["table"]);
        var result = Fixtures.Json(await harness.PreviewAndConfirm("set_labels", args));

        Assert.AreEqual("acme_priority", (string?)result["optionSet"]);
        var option = harness.Single<UpdateOptionValueRequest>();
        Assert.AreEqual(("acme_priority", null, null), (option.OptionSetName, option.EntityLogicalName, option.AttributeLogicalName));
        Assert.IsFalse(option.Parameters.ContainsKey("Description"));
        Assert.AreEqual("<importexportxml><optionsets><optionset>acme_priority</optionset></optionsets></importexportxml>", harness.Single<PublishXmlRequest>().ParameterXml);
        Assert.IsNull(harness.Audit.Entries[^1].Columns);
    }

    [TestMethod]
    public async Task SetLabels_ColumnWithGlobalChoice_PublishesTableAndChoice()
    {
        var harness = new CustomizingHarness { Attribute = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = CustomizingHarness.GlobalChoice() } };

        await harness.PreviewAndConfirm("set_labels", """{"table":"account","column":"industrycode","options":[{"value":100000000,"label":{"1033":"Lowest"}}]}""");

        Assert.AreEqual("acme_priority", harness.Single<UpdateOptionValueRequest>().OptionSetName);
        Assert.AreEqual(
            "<importexportxml><entities><entity>account</entity></entities><optionsets><optionset>acme_priority</optionset></optionsets></importexportxml>",
            harness.Single<PublishXmlRequest>().ParameterXml);
    }

    [TestMethod]
    [DataRow("""{"table":"account","column":"industrycode"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"optionSet":"acme_priority"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":{"1036":"x"}}""", "mcp.customizing.languageNotProvisioned")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":{"en":"x"}}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":{"1033":" "}}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":{"1033":1}}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":"x"}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":null,"options":[{"value":9,"label":{"1033":"x"}}]}""", "customizing.option.unknown")]
    [DataRow("""{"table":"account","column":"industrycode","options":[{"value":"1","label":{"1033":"x"}}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","options":[{"value":1}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","options":[{"value":1,"label":{"1033":"a"}},{"value":1,"label":{"1033":"b"}}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","options":[{"value":2147483648,"label":{"1033":"a"}}]}""", "mcp.tool.argumentInvalid")]
    public async Task SetLabels_BadArguments_Fail(string args, string code)
    {
        var harness = new CustomizingHarness();

        Assert.AreEqual(code, Fixtures.ErrorCode(await harness.Call("set_labels", args)));
        Assert.IsFalse(harness.Requests.Any(request => request is UpdateAttributeRequest or UpdateOptionValueRequest or PublishXmlRequest));
    }

    [TestMethod]
    public async Task SetLabels_OptionsOnly_ChangeNoColumnLabel_AndAcceptSeveralOptions()
    {
        var harness = new CustomizingHarness();

        await harness.PreviewAndConfirm("set_labels", """{"table":"account","column":"industrycode","options":[{"value":1,"label":{"1031":"Laden"}},{"value":2,"label":{"1031":"Dienste"}}]}""");

        CollectionAssert.AreEqual(new[] { 1, 2 }, harness.Requests.OfType<UpdateOptionValueRequest>().Select(request => request.Value).ToArray());
        Assert.IsFalse(harness.Requests.OfType<UpdateAttributeRequest>().Any());
    }

    [TestMethod]
    [DataRow("""{"table":"account","column":"industrycode"}""", "argument displayName")]
    [DataRow("""{"table":"account","column":"industrycode","displayName":{"en":"x"}}""", "argument displayName")]
    [DataRow("""{"table":"account","column":"industrycode","description":{"1033":" "}}""", "argument description")]
    [DataRow("""{"table":"account","column":"industrycode","description":{"1036":"x"}}""", "(provisioned: 1031, 1033)")]
    public async Task SetLabels_Errors_NameTheArgument(string args, string text) =>
        StringAssert.Contains(Fixtures.Text(await new CustomizingHarness().Call("set_labels", args)), text);

    [TestMethod]
    public async Task SetLabels_Elicitation_NamesTheTableOrTheChoice()
    {
        var channel = new RecordingChannel();
        var harness = new CustomizingHarness { Attribute = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = CustomizingHarness.GlobalChoice() } };

        await harness.Call("set_labels", """{"table":"account","column":"industrycode","options":[{"value":100000000,"label":{"1033":"Lowest"}}]}""", channel);
        await harness.Call("set_labels", """{"optionSet":"acme_priority","options":[{"value":100000000,"label":{"1033":"Lowest"}}]}""", channel);

        StringAssert.Contains(channel.Messages[0], "on table account in");
        StringAssert.Contains(channel.Messages[1], "on table acme_priority in");
        Assert.AreEqual(2, harness.Requests.OfType<UpdateOptionValueRequest>().Count());
    }

    [TestMethod]
    public async Task SetExternalValues_MultiSelectChoice_IsAccepted()
    {
        var harness = new CustomizingHarness { Attribute = new MultiSelectPicklistAttributeMetadata { LogicalName = "acme_tags", OptionSet = CustomizingHarness.Choice().OptionSet } };

        var preview = Fixtures.Json(await harness.Call("set_external_values", """{"table":"acme_project","column":"acme_tags","solution":"AcmeDev","values":[{"value":2,"externalValue":"S"}]}"""));

        Assert.AreEqual("Services", (string?)preview["preview"]!["values"]![0]!["label"]);
    }

    [TestMethod]
    public async Task OrganizationServiceReader_ExecuteRead_NeedsARequest() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new OrganizationServiceReader(Fixtures.Service()).ExecuteReadAsync(null!, CancellationToken.None));

    private sealed class RecordingChannel : IConfirmationChannel
    {
        public List<string> Messages { get; } = [];

        public Task<ConfirmationAnswer> AskAsync(string message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(ConfirmationAnswer.Accepted);
        }
    }

    [TestMethod]
    public async Task SetLabels_OptionsOfATextColumn_Fail()
    {
        var harness = new CustomizingHarness { Attribute = new StringAttributeMetadata { LogicalName = "name" } };

        Assert.AreEqual("mcp.metadata.notChoice", Fixtures.ErrorCode(await harness.Call("set_labels", """{"table":"account","column":"name","options":[{"value":1,"label":{"1033":"x"}}]}""")));
    }

    [TestMethod]
    public async Task SetExternalValues_LocalChoice_ImportsOnlyThatColumn()
    {
        var harness = new CustomizingHarness();
        const string args = """{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":1,"externalValue":""},{"value":2,"externalValue":"SVC"}]}""";

        var preview = Fixtures.Json(await harness.Call("set_external_values", args))["preview"]!.AsObject();
        Assert.AreEqual(
            "{\"operation\":\"set_external_values\",\"table\":\"account\",\"solution\":\"AcmeDev\",\"values\":[{\"value\":1,\"label\":\"Retail\",\"current\":\"R\",\"new\":\"\"},"
            + "{\"value\":2,\"label\":\"Services\",\"new\":\"SVC\"}],\"column\":\"industrycode\",\"environment\":\"contoso.example.invalid\",\"environmentType\":\"dev\",\"profile\":\"dev\"}",
            preview.ToJsonString());

        var result = Fixtures.Json(await harness.PreviewAndConfirm("set_external_values", args));

        Assert.AreEqual("account.industrycode", (string?)result["published"]);
        CollectionAssert.AreEqual(
            new[] { "RetrieveAttribute", "PublishXml", "ExportSolution", "ImportSolution", "PublishXml" },
            harness.RequestNames.ToArray());
        var customizations = XElement.Parse(CustomizingHarness.Part(harness.Single<ImportSolutionRequest>().CustomizationFile, "customizations.xml"));
        Assert.AreEqual("industrycode", customizations.Descendants("attribute").Single().Element("LogicalName")!.Value);
        CollectionAssert.AreEqual(new[] { string.Empty, "SVC" }, customizations.Descendants("option").Select(option => (string?)option.Attribute("ExternalValue")).ToArray());
        CollectionAssert.AreEqual(new[] { "industrycode" }, harness.Audit.Entries[^1].Columns!.ToArray());
    }

    [TestMethod]
    public async Task SetExternalValues_GlobalChoice_ViaColumnOrName_ImportsTheChoice()
    {
        var harness = new CustomizingHarness { Attribute = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = CustomizingHarness.GlobalChoice() } };

        var viaColumn = Fixtures.Json(await harness.PreviewAndConfirm("set_external_values", """{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":100000000,"externalValue":"L"}]}"""));
        var viaName = Fixtures.Json(await harness.PreviewAndConfirm("set_external_values", """{"optionSet":"acme_priority","solution":"AcmeDev","values":[{"value":100000000,"externalValue":"L"}]}"""));

        Assert.AreEqual(("acme_priority", "acme_priority"), ((string?)viaColumn["published"], (string?)viaName["published"]));
        Assert.AreEqual("acme_priority", (string?)viaName["optionSet"]);
        var customizations = XElement.Parse(CustomizingHarness.Part(harness.Single<ImportSolutionRequest>().CustomizationFile, "customizations.xml"));
        Assert.AreEqual("L", (string?)customizations.Element("optionsets")!.Descendants("option").Single().Attribute("ExternalValue"));
        Assert.IsFalse(customizations.Element("Entities")!.HasElements);
        Assert.AreEqual("<importexportxml><optionsets><optionset>acme_priority</optionset></optionsets></importexportxml>", harness.Requests.OfType<PublishXmlRequest>().First().ParameterXml);
    }

    [TestMethod]
    [DataRow("""{"table":"account","column":"industrycode","solution":"AcmeDev"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","column":"industrycode","values":[{"value":1,"externalValue":"x"}]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":1,"externalValue":1}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":1}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":1,"externalValue":"a"},{"value":1,"externalValue":"b"}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":5,"externalValue":"a"}]}""", "customizing.option.unknown")]
    [DataRow("""{"table":"account","column":"name","solution":"AcmeDev","values":[{"value":1,"externalValue":"a"}]}""", "mcp.metadata.notChoice")]
    public async Task SetExternalValues_BadArguments_Fail(string args, string code) =>
        Assert.AreEqual(code, Fixtures.ErrorCode(await new CustomizingHarness().Call("set_external_values", args)));

    [TestMethod]
    public async Task SetExternalValues_ChoiceNotInSolution_FailsAtExecution_AfterPublishing()
    {
        var harness = new CustomizingHarness(customizations: "<ImportExportXml><Entities /><optionsets /></ImportExportXml>");

        var result = await harness.PreviewAndConfirm("set_external_values", """{"table":"account","column":"industrycode","solution":"AcmeDev","values":[{"value":1,"externalValue":"x"}]}""");

        Assert.AreEqual("customizing.solution.componentMissing", Fixtures.ErrorCode(result));
        Assert.IsFalse(harness.Requests.OfType<ImportSolutionRequest>().Any());
    }
}
