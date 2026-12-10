// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

[TestClass]
public sealed class PluginScaffolderTests
{
    private static ScaffoldPlan Plan(string name, string table, string message, string stage, string mode = "Synchronous", MemoryFiles? files = null) =>
        PluginScaffolder.Plan(new PluginRequest(name, table, message, stage, mode), Repository.Project(files ?? Repository.Template()));

    [TestMethod]
    public void Plan_CreatesThePluginAndItsTest()
    {
        var plan = Plan("AccountAudit", "account", "Update", "PostOperation", "Asynchronous");

        CollectionAssert.AreEqual(
            new[]
            {
                new FileOperation(FileAction.Create, "backend/Plugins/AccountAuditPlugin.cs", Golden.Content(plan, "backend/Plugins/AccountAuditPlugin.cs")),
                new FileOperation(FileAction.Create, "backend/Plugins.Tests/AccountAuditPluginTests.cs", Golden.Content(plan, "backend/Plugins.Tests/AccountAuditPluginTests.cs")),
            },
            plan.Operations.ToArray());
        Golden.Assert("plugin-update-async", plan.Operations[0].Content);
        Golden.Assert("plugin-update-async-tests", plan.Operations[1].Content);
    }

    [TestMethod]
    public void Plan_ForReferenceMessage_UsesTheReferenceAndItsTestTarget()
    {
        var plan = Plan("AccountPurgePlugin", "account", "Delete", "PreValidation");

        Assert.AreEqual("backend/Plugins/AccountPurgePlugin.cs", plan.Operations[0].Path);
        Assert.AreEqual("backend/Plugins.Tests/AccountPurgePluginTests.cs", plan.Operations[1].Path);
        Golden.Assert("plugin-delete", plan.Operations[0].Content);
        Golden.Assert("plugin-delete-tests", plan.Operations[1].Content);
    }

    [TestMethod]
    [DataRow("Create", "new Account()", false)]
    [DataRow("Update", "new Account()", false)]
    [DataRow("Upsert", "new Account()", false)]
    [DataRow("Assign", "new EntityReference(Account.EntityLogicalName, Guid.NewGuid())", true)]
    [DataRow("Delete", "new EntityReference(Account.EntityLogicalName, Guid.NewGuid())", true)]
    [DataRow("SetState", "new EntityReference(Account.EntityLogicalName, Guid.NewGuid())", true)]
    public void Plan_EveryMessage_UsesTheMatchingTarget(string message, string target, bool reference)
    {
        var plan = Plan("Thing", "account", message, "PreOperation");

        StringAssert.Contains(plan.Operations[0].Content, "PluginMessage." + message + ",", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[1].Content, ".Message(PluginMessage." + message + ")", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[0].Content, reference ? "execution.Context.GetTargetReference()" : "execution.Context.GetTarget<Account>()", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[0].Content, "Name = \"Thing: " + message.ToLowerInvariant() + "\"", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[1].Content, ".Target(" + target + ")", System.StringComparison.Ordinal);
        Assert.AreEqual(reference, plan.Operations[1].Content.Contains("using Microsoft.Xrm.Sdk;", System.StringComparison.Ordinal));
        Assert.AreEqual(reference, plan.Operations[1].Content.Contains("using System;", System.StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("PreValidation", "PreOperation")]
    [DataRow("PreOperation", "PostOperation")]
    [DataRow("PostOperation", "PreOperation")]
    public void Plan_EveryStage_IsUsedInTheStepAndTheTest(string stage, string other)
    {
        var plan = Plan("Thing", "account", "Create", stage);

        StringAssert.Contains(plan.Operations[0].Content, "PluginStage." + stage + ",\n", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[1].Content, ".Stage(TestStage." + stage + ")", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[1].Content, ".Stage(TestStage." + other + ")", System.StringComparison.Ordinal);
        Assert.IsFalse(plan.Operations[0].Content.Contains("PluginMode", System.StringComparison.Ordinal));
        Assert.IsFalse(plan.Operations[1].Content.Contains("ExecutionMode", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void Plan_Summary_NamesMessageTableAndStage()
    {
        var plan = Plan("Thing", "account", "Create", "PreOperation");

        StringAssert.Contains(plan.Operations[0].Content, "/// Handles Create of account in the PreOperation stage.", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_InvalidInput_FailsWithAKeyedError()
    {
        Assert.AreEqual(("scaffold.name.notPascalCase", "name=account"), Assertions.Fails(() => Plan("account", "account", "Create", "PreOperation")));
        Assert.AreEqual(("scaffold.name.notLogicalName", "name=Account"), Assertions.Fails(() => Plan("Thing", "Account", "Create", "PreOperation")));
        Assert.AreEqual(
            ("scaffold.plugin.messageUnsupported", "message=Retrieve; supported=Create, Update, Upsert, Assign, Delete, SetState"),
            Assertions.Fails(() => Plan("Thing", "account", "Retrieve", "PreOperation")));
        Assert.AreEqual(
            ("scaffold.plugin.stageUnsupported", "stage=MainOperation; supported=PreValidation, PreOperation, PostOperation"),
            Assertions.Fails(() => Plan("Thing", "account", "Create", "MainOperation")));
        Assert.AreEqual("scaffold.plugin.stageUnsupported", Assertions.Code(() => Plan("Thing", "account", "Create", "preoperation")));
        Assert.AreEqual("scaffold.plugin.messageUnsupported", Assertions.Code(() => Plan("Thing", "account", "create", "PreOperation")));
    }

    [TestMethod]
    public void Plan_InvalidMode_Fails()
    {
        Assert.AreEqual(
            ("scaffold.plugin.modeUnsupported", "mode=Parallel; supported=Synchronous, Asynchronous"),
            Assertions.Fails(() => Plan("Thing", "account", "Create", "PostOperation", "Parallel")));
    }

    [TestMethod]
    [DataRow("PreValidation")]
    [DataRow("PreOperation")]
    public void Plan_AsynchronousBeforePostOperation_Fails(string stage)
    {
        Assert.AreEqual("scaffold.plugin.asyncStage", Assertions.Code(() => Plan("Thing", "account", "Create", stage, "Asynchronous")));
    }

    [TestMethod]
    public void Plan_AsynchronousInPostOperation_IsAccepted()
    {
        var plan = Plan("Thing", "account", "Create", "PostOperation", "Asynchronous");

        StringAssert.Contains(plan.Operations[0].Content, "PluginStage.PostOperation,\n    PluginMode.Asynchronous,\n", System.StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[1].Content, ".Mode(ExecutionMode.Asynchronous)", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_TableMustBeConfiguredAndHaveASnapshot()
    {
        Assert.AreEqual(("scaffold.table.notConfigured", "table=contact"), Assertions.Fails(() => Plan("Thing", "contact", "Create", "PreOperation")));

        var files = Repository.Template();
        files.Files["d365tools.config.json"] = files.Files["d365tools.config.json"].Replace("\"tables\": [\"account\"]", "\"tables\": [\"account\", \"contact\"]", System.StringComparison.Ordinal);
        Assert.AreEqual(
            ("scaffold.table.snapshotInvalid", "table=contact; path=metadata/tables/contact.json"),
            Assertions.Fails(() => Plan("Thing", "contact", "Create", "PreOperation", files: files)));

        files.Files["metadata/tables/contact.json"] = "{}";
        Assert.AreEqual("scaffold.table.snapshotInvalid", Assertions.Code(() => Plan("Thing", "contact", "Create", "PreOperation", files: files)));

        files.Files["metadata/tables/contact.json"] = "{\"schemaName\":\"Contact\"}";
        StringAssert.Contains(Plan("Thing", "contact", "Create", "PreOperation", files: files).Operations[0].Content, "Contact.EntityLogicalName", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_ExistingClass_IsNeverOverwritten()
    {
        var files = Repository.Template();

        Assert.AreEqual(
            ("scaffold.file.exists", "path=backend/Plugins/AccountNumberPlugin.cs"),
            Assertions.Fails(() => Plan("AccountNumber", "account", "Create", "PreOperation", files: files)));
    }

    [TestMethod]
    public void Plan_ExistingTest_IsNeverOverwritten()
    {
        var files = Repository.Template();
        files.Files["backend/Plugins.Tests/ThingPluginTests.cs"] = "x";

        Assert.AreEqual(
            ("scaffold.file.exists", "path=backend/Plugins.Tests/ThingPluginTests.cs"),
            Assertions.Fails(() => Plan("Thing", "account", "Create", "PreOperation", files: files)));
    }
}

[TestClass]
public sealed class CustomApiScaffolderTests
{
    /// <summary>The template without the reference plug-in of the API, so the scaffold can write it again.</summary>
    private static MemoryFiles WithoutReferencePlugin()
    {
        var files = Repository.Template();
        files.Files.Remove("backend/Plugins/CalculateScorePlugin.cs");
        files.Files.Remove("backend/Plugins.Tests/CalculateScorePluginTests.cs");
        return files;
    }

    private static ScaffoldPlan Plan(MemoryFiles files, string name, string? displayName = null, string? description = null) =>
        CustomApiScaffolder.Plan(new CustomApiRequest(name, displayName, description), Repository.Project(files));

    [TestMethod]
    public void Plan_ReferenceApi_ReproducesTheReferenceDeclarations()
    {
        var plan = Plan(WithoutReferencePlugin(), "acme_CalculateScore", "Calculate score", "Calculates the score of an account.");

        Assert.AreEqual("backend/Plugins/CalculateScorePlugin.cs", plan.Operations[0].Path);
        Assert.AreEqual("backend/Plugins.Tests/CalculateScorePluginTests.cs", plan.Operations[1].Path);
        Golden.Assert("custom-api", plan.Operations[0].Content);
        Golden.Assert("custom-api-tests", plan.Operations[1].Content);
    }

    [TestMethod]
    public void Plan_WithoutDisplayNameAndDescription_LeavesThemOut()
    {
        var content = Plan(WithoutReferencePlugin(), "acme_CalculateScore").Operations[0].Content;

        StringAssert.Contains(content, "[CustomApi(\n    Acme_CalculateScoreRequest.MessageName)]\n", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_TextOptions_AreEscaped()
    {
        var content = Plan(WithoutReferencePlugin(), "acme_CalculateScore", "A \"q\" \\ x", "l1\r\nl2").Operations[0].Content;

        StringAssert.Contains(content, "DisplayName = \"A \\\"q\\\" \\\\ x\"", System.StringComparison.Ordinal);
        StringAssert.Contains(content, "Description = \"l1\\r\\nl2\"", System.StringComparison.Ordinal);
    }

    private static MemoryFiles WithApi(string apiJson, string? extraTables = null)
    {
        var files = WithoutReferencePlugin();
        files.Files["metadata/customapis.json"] = "{\"customApis\":[" + apiJson + "]}";
        files.Files["d365tools.config.json"] = files.Files["d365tools.config.json"].Replace("\"customApis\": [\"acme_CalculateScore\"]", "\"customApis\": [\"acme_CalculateScore\", \"acme_other\"]", System.StringComparison.Ordinal);
        if (extraTables is not null)
        {
            files.Files["metadata/tables/contact.json"] = "{\"schemaName\":\"" + extraTables + "\"}";
            files.Files["d365tools.config.json"] = files.Files["d365tools.config.json"].Replace("\"tables\": [\"account\"]", "\"tables\": [\"account\", \"contact\"]", System.StringComparison.Ordinal);
        }

        return files;
    }

    [TestMethod]
    public void Plan_BoundFunction_DeclaresBindingAndFunction()
    {
        var files = WithApi(
            """
            {"uniqueName":"acme_other","bindingType":"entityCollection","boundTable":"contact","isFunction":true,
             "requestParameters":[{"uniqueName":"Items","type":"entityCollection","table":"contact","isOptional":true},{"uniqueName":"Note","type":"string"}],
             "responseProperties":[{"uniqueName":"Owner","type":"entityReference","table":"contact","isOptional":true}]}
            """,
            "Contact");

        var content = Plan(files, "acme_other").Operations[0].Content;

        StringAssert.Contains(content, "[CustomApi(\n    Acme_otherRequest.MessageName,\n    IsFunction = true,\n    BindingType = CustomApiBindingType.EntityCollection,\n    BoundTable = Contact.EntityLogicalName)]\n", System.StringComparison.Ordinal);
        StringAssert.Contains(content, "[CustomApiRequestParameter(Acme_otherRequest.ParameterNames.Items, CustomApiParameterType.EntityCollection, IsOptional = true, Table = Contact.EntityLogicalName)]\n", System.StringComparison.Ordinal);
        StringAssert.Contains(content, "[CustomApiRequestParameter(Acme_otherRequest.ParameterNames.Note, CustomApiParameterType.String)]\n", System.StringComparison.Ordinal);
        StringAssert.Contains(content, "[CustomApiResponseProperty(Acme_otherResponse.ResultNames.Owner, CustomApiParameterType.EntityReference, Table = Contact.EntityLogicalName)]\n", System.StringComparison.Ordinal);
        StringAssert.Contains(content, "public sealed partial class OtherPlugin", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_EntityBoundApi_UsesTheEntityBinding()
    {
        var files = WithApi(
            """{"uniqueName":"acme_other","bindingType":"entity","boundTable":"contact","isFunction":false,"requestParameters":[],"responseProperties":[]}""",
            "Contact");

        var content = Plan(files, "acme_other").Operations[0].Content;

        StringAssert.Contains(content, "BindingType = CustomApiBindingType.Entity,\n    BoundTable = Contact.EntityLogicalName)]\n", System.StringComparison.Ordinal);
        Assert.IsFalse(content.Contains("IsFunction", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void Plan_GlobalAction_HasNoBindingOrFunctionOption()
    {
        var files = WithApi("""{"uniqueName":"acme_other","bindingType":"global","isFunction":false,"requestParameters":[],"responseProperties":[]}""");

        var content = Plan(files, "acme_other").Operations[0].Content;

        StringAssert.Contains(content, "[CustomApi(\n    Acme_otherRequest.MessageName)]\npublic sealed partial class OtherPlugin", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Plan_ApiMissingFromTheSnapshotOrConfiguration_Fails()
    {
        var files = WithApi("""{"uniqueName":"acme_x","bindingType":"global","isFunction":false,"requestParameters":[],"responseProperties":[]}""");

        Assert.AreEqual(("scaffold.customApi.notInSnapshot", "name=acme_other; path=metadata/customapis.json"), Assertions.Fails(() => Plan(files, "acme_other")));
        Assert.AreEqual(("scaffold.customApi.notConfigured", "name=acme_third"), Assertions.Fails(() => Plan(files, "acme_third")));

        files.Files.Remove("metadata/customapis.json");
        Assert.AreEqual("scaffold.customApi.notInSnapshot", Assertions.Code(() => Plan(files, "acme_other")));
    }

    [TestMethod]
    public void Plan_NameWithoutPublisherPrefix_Fails()
    {
        Assert.AreEqual(("scaffold.name.notCustomApi", "name=CalculateScore"), Assertions.Fails(() => Plan(WithoutReferencePlugin(), "CalculateScore")));
    }

    [TestMethod]
    public void Plan_ExistingReferencePlugin_IsNeverOverwritten()
    {
        Assert.AreEqual(
            ("scaffold.file.exists", "path=backend/Plugins/CalculateScorePlugin.cs"),
            Assertions.Fails(() => Plan(Repository.Template(), "acme_CalculateScore")));
    }

    [TestMethod]
    public void Plan_ExistingTest_IsNeverOverwritten()
    {
        var files = WithoutReferencePlugin();
        files.Files["backend/Plugins.Tests/CalculateScorePluginTests.cs"] = "x";

        Assert.AreEqual(
            ("scaffold.file.exists", "path=backend/Plugins.Tests/CalculateScorePluginTests.cs"),
            Assertions.Fails(() => Plan(files, "acme_CalculateScore")));
    }
}
