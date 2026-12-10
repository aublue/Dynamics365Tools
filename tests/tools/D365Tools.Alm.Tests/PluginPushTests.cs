// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Push;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;
using static D365Tools.Alm.Tests.TestSupport.Registrations;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class PluginPushTests
{
    private static PluginPushRequest Request(AlmHarness harness, PluginManifest manifest, bool apply = false) =>
        new(Write(harness.Dir, manifest), AssemblyPath, AlmHarness.Lock(), apply);

    private static void Registered(AlmHarness harness, Entity? assembly, Entity[] types, Entity[] steps, Entity[] images)
    {
        harness.Service.Answer("pluginassembly", assembly is null ? [] : [assembly]);
        harness.Service.Answer("plugintype", types);
        harness.Service.Answer("sdkmessageprocessingstep", steps);
        harness.Service.Answer("sdkmessageprocessingstepimage", images);
    }

    private static void RegisteredAsManifest(AlmHarness harness) =>
        Registered(harness, AssemblyRow(), [TypeRow()], [StepRow(CreateStep()), StepRow(UpdateStep())], [ImageRow(Image(), UpdateStepId)]);

    [TestMethod]
    public async Task DryRun_NothingRegistered_PlansEveryCreate_InOrder()
    {
        using var harness = new AlmHarness();
        Registered(harness, null, [], [], []);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "create assembly D365Tools.Alm (10000000-0000-0000-0000-000000000000)",
                "create type Acme.Plugins.AccountPlugin (20000000-0000-0000-0000-000000000000)",
                "create step Account: create (30000000-0000-0000-0000-000000000001)",
                "create step Account: update (30000000-0000-0000-0000-000000000002)",
                "create image PreImage (40000000-0000-0000-0000-000000000001)",
            },
            Lines(result.Plan));
        Assert.AreEqual("D365Tools.Alm", result.Assembly);
        Assert.IsFalse(result.Applied);
        Assert.AreEqual(0, harness.Service.Executed<ExecuteTransactionRequest>().Count);
        Assert.AreEqual(0, harness.Service.Queries("plugintype").Count);
    }

    [TestMethod]
    public async Task DryRun_RegisteredAsTheManifest_IsEmpty_AndQueriesEfficiently()
    {
        using var harness = new AlmHarness();
        RegisteredAsManifest(harness);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        Assert.AreEqual(0, result.Plan.Count);
        var assembly = harness.Service.Queries("pluginassembly").Single();
        Assert.AreEqual(AssemblyName, assembly.Condition("name").Values[0]);
        Assert.AreEqual(ConditionOperator.Equal, assembly.Condition("name").Operator);
        Assert.AreEqual(1, assembly.TopCount);
        CollectionAssert.AreEqual(new[] { "name", "version", "culture", "publickeytoken", "content" }, assembly.ColumnSet.Columns);
        var type = harness.Service.Queries("plugintype").Single();
        Assert.AreEqual(AssemblyId, type.Condition("pluginassemblyid").Values[0]);
        Assert.AreEqual(ConditionOperator.Equal, type.Condition("pluginassemblyid").Operator);
        CollectionAssert.AreEqual(new[] { "typename" }, type.ColumnSet.Columns);
        var step = harness.Service.Queries("sdkmessageprocessingstep").Single();
        Assert.AreEqual(ConditionOperator.In, step.Condition("plugintypeid").Operator);
        CollectionAssert.AreEqual(new object[] { TypeId }, step.Condition("plugintypeid").Values);
        CollectionAssert.AreEqual(new[] { "name", "description", "stage", "mode", "rank", "filteringattributes", "asyncautodelete", "plugintypeid" }, step.ColumnSet.Columns);
        var message = step.LinkEntities[0];
        Assert.AreEqual(("sdkmessage", "sdkmessageid", "sdkmessageid", "message", JoinOperator.Inner), (message.LinkToEntityName, message.LinkFromAttributeName, message.LinkToAttributeName, message.EntityAlias, message.JoinOperator));
        CollectionAssert.AreEqual(new[] { "name" }, message.Columns.Columns);
        var filter = step.LinkEntities[1];
        Assert.AreEqual(("sdkmessagefilter", "sdkmessagefilterid", "sdkmessagefilterid", "filter", JoinOperator.LeftOuter), (filter.LinkToEntityName, filter.LinkFromAttributeName, filter.LinkToAttributeName, filter.EntityAlias, filter.JoinOperator));
        CollectionAssert.AreEqual(new[] { "primaryobjecttypecode" }, filter.Columns.Columns);
        var image = harness.Service.Queries("sdkmessageprocessingstepimage").Single();
        Assert.AreEqual(ConditionOperator.In, image.Condition("sdkmessageprocessingstepid").Operator);
        CollectionAssert.AreEqual(new object[] { CreateStepId, UpdateStepId }, image.Condition("sdkmessageprocessingstepid").Values);
        CollectionAssert.AreEqual(new[] { "name", "entityalias", "imagetype", "messagepropertyname", "attributes", "sdkmessageprocessingstepid" }, image.ColumnSet.Columns);
    }

    [TestMethod]
    public async Task DryRun_Differences_UpdateDeleteAndIgnoreForeignTypes()
    {
        using var harness = new AlmHarness();
        var strayStep = new StepEntry(Guid.Parse("30000000-0000-0000-0000-0000000000ff"), "Stray", null, "Delete", "account", "preOperation", "synchronous", 1, null, false, "callingUser", null, null, []);
        var foreignType = Guid.Parse("20000000-0000-0000-0000-0000000000ff");
        Registered(
            harness,
            AssemblyRow(content: [1, 2, 3], version: "0.9.0.0"),
            [TypeRow(), TypeRow(foreignType)],
            [StepRow(CreateStep(), rank: 9), StepRow(UpdateStep() with { FilteringAttributes = ["name"] }), StepRow(strayStep)],
            [
                ImageRow(Image(), UpdateStepId),
                ImageRow(Image() with { Name = "Old" }, UpdateStepId, Guid.Parse("40000000-0000-0000-0000-0000000000aa")),
                ImageRow(Image() with { Name = "OfStray" }, strayStep.Id, Guid.Parse("40000000-0000-0000-0000-0000000000bb")),
            ]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "update assembly D365Tools.Alm (10000000-0000-0000-0000-000000000000): version, content",
                "delete step Stray (30000000-0000-0000-0000-0000000000ff)",
                "delete image Old (40000000-0000-0000-0000-0000000000aa)",
                "update step Account: create (30000000-0000-0000-0000-000000000001): rank",
                "update step Account: update (30000000-0000-0000-0000-000000000002): filteringAttributes",
            },
            Lines(result.Plan));
    }

    [TestMethod]
    public async Task DryRun_StepsAndImagesOfOtherAssemblies_AreNeverPlannedForDeletion()
    {
        using var harness = new AlmHarness();
        var otherType = Guid.Parse("20000000-0000-0000-0000-0000000000ee");
        var otherStep = new StepEntry(Guid.Parse("30000000-0000-0000-0000-0000000000ee"), "OtherAssembly", null, "Delete", "account", "preOperation", "synchronous", 1, null, false, "callingUser", null, null, []);
        // The fake answers every query with all rows, like a lax server would.
        Registered(
            harness,
            AssemblyRow(content: [1, 2, 3]),
            [TypeRow()],
            [StepRow(CreateStep()), StepRow(UpdateStep()), StepRow(otherStep, typeId: otherType)],
            [ImageRow(Image(), UpdateStepId), ImageRow(Image() with { Name = "OfOther" }, otherStep.Id, Guid.Parse("40000000-0000-0000-0000-0000000000ee"))]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None);

        Assert.IsFalse(result.Plan.Any(item => item.Id == otherStep.Id || item.Name is "OfOther"));
        Assert.IsFalse(result.Plan.Any(item => item.Action == PlanAction.Delete));
        CollectionAssert.AreEqual(new object[] { TypeId }, harness.Service.Queries("sdkmessageprocessingstep").Single().Condition("plugintypeid").Values);
    }

    [TestMethod]
    public async Task DryRun_ImagesNotDesired_AreDeleted_WhileTheirStepStays()
    {
        using var harness = new AlmHarness();
        var post = Image() with { Id = Guid.Parse("40000000-0000-0000-0000-000000000002"), Name = "PostImage", Type = "post" };
        var step = UpdateStep() with { Images = [Image(), post] };
        Registered(
            harness,
            AssemblyRow(),
            [TypeRow()],
            [StepRow(step)],
            [ImageRow(Image(), UpdateStepId), ImageRow(post, UpdateStepId), ImageRow(Image() with { Name = "Old" }, UpdateStepId, Guid.Parse("40000000-0000-0000-0000-0000000000aa"))]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(step)), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "delete image Old (40000000-0000-0000-0000-0000000000aa)" }, Lines(result.Plan));
    }

    [TestMethod]
    public async Task DryRun_AssemblyWithoutContentInDev_NeedsAContentUpdate()
    {
        using var harness = new AlmHarness();
        var assembly = AssemblyRow();
        assembly.Attributes.Remove("content");
        Registered(harness, assembly, [TypeRow()], [StepRow(CreateStep()), StepRow(UpdateStep())], [ImageRow(Image(), UpdateStepId)]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update assembly D365Tools.Alm (10000000-0000-0000-0000-000000000000): content" }, Lines(result.Plan));
    }

    [TestMethod]
    public async Task DryRun_StepAndImageFields_AreComparedOneByOne()
    {
        using var harness = new AlmHarness();
        var other = Guid.Parse("20000000-0000-0000-0000-0000000000ee");
        var changedStep = StepRow(CreateStep() with { Name = "n", Description = "d", Stage = "preOperation", Mode = "synchronous", AsyncAutoDelete = false }, typeId: other, table: "contact");
        changedStep["message.name"] = new AliasedValue("sdkmessage", "name", "Update");
        var changedImage = ImageRow(Image() with { Name = "n", EntityAlias = "a", Type = "post", MessagePropertyName = "Id", Attributes = ["x"] }, UpdateStepId);
        Registered(harness, AssemblyRow(), [TypeRow(), TypeRow(other)], [changedStep, StepRow(UpdateStep())], [changedImage]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "update step Account: create (30000000-0000-0000-0000-000000000001): name, description, pluginType, message, table, stage, mode, asyncAutoDelete",
                "update image PreImage (40000000-0000-0000-0000-000000000001): name, entityAlias, imageType, messagePropertyName, attributes",
            },
            Lines(result.Plan));
    }

    [TestMethod]
    public async Task DryRun_AssemblyCultureAndToken_AreCompared()
    {
        using var harness = new AlmHarness();
        var assembly = AssemblyRow();
        assembly["culture"] = "de";
        assembly["publickeytoken"] = "abc";
        Registered(harness, assembly, [TypeRow()], [StepRow(CreateStep()), StepRow(UpdateStep())], [ImageRow(Image(), UpdateStepId)]);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update assembly D365Tools.Alm (10000000-0000-0000-0000-000000000000): culture, publicKeyToken" }, Lines(result.Plan));
    }

    [TestMethod]
    public async Task DryRun_TypesWithoutSteps_DoNotQueryImages()
    {
        using var harness = new AlmHarness();
        Registered(harness, AssemblyRow(), [TypeRow()], [], []);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        Assert.AreEqual(3, result.Plan.Count);
        Assert.AreEqual(0, harness.Service.Queries("sdkmessageprocessingstepimage").Count);
    }

    [TestMethod]
    public async Task DryRun_AssemblyWithoutTypes_DoesNotQuerySteps()
    {
        using var harness = new AlmHarness();
        Registered(harness, AssemblyRow(), [], [], []);

        await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None);

        Assert.AreEqual(0, harness.Service.Queries("sdkmessageprocessingstep").Count);
    }

    [TestMethod]
    public async Task DryRun_MessageOnlyStep_MatchesAFilterOfNone()
    {
        using var harness = new AlmHarness();
        var step = CreateStep() with { Message = "acme_Calculate", Table = null };
        Registered(harness, AssemblyRow(), [TypeRow()], [StepRow(step, table: "none")], []);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(step)), CancellationToken.None);

        Assert.AreEqual(0, result.Plan.Count);
    }

    [TestMethod]
    public async Task DryRun_MessageOnlyStepWithoutFilter_Matches()
    {
        using var harness = new AlmHarness();
        var step = CreateStep() with { Message = "acme_Calculate", Table = null };
        Registered(harness, AssemblyRow(), [TypeRow()], [StepRow(step)], []);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(step)), CancellationToken.None);

        Assert.AreEqual(0, result.Plan.Count);
    }

    [TestMethod]
    public async Task AssemblyRegisteredWithAnotherId_IsAConflict()
    {
        using var harness = new AlmHarness();
        var other = Guid.Parse("99999999-0000-0000-0000-000000000000");
        Registered(harness, new Entity("pluginassembly", other) { ["name"] = AssemblyName }, [], [], []);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest()), CancellationToken.None));

        Assert.AreEqual("alm.plugin.idConflict", error.ErrorCode);
        Assert.AreEqual(AssemblyName, error.Argument("name"));
        Assert.AreEqual(other, error.Argument("id"));
    }

    [TestMethod]
    public async Task ManifestOfAnotherAssembly_IsAMismatch()
    {
        using var harness = new AlmHarness();
        var manifest = Manifest() with { Assembly = new AssemblyEntry(AssemblyId, "Acme.Plugins", "1.0.0.0", "neutral", null) };

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, Request(harness, manifest), CancellationToken.None));

        Assert.AreEqual("alm.plugin.assemblyMismatch", error.ErrorCode);
        Assert.AreEqual("Acme.Plugins", error.Argument("expected"));
        Assert.AreEqual(AssemblyName, error.Argument("actual"));
    }

    [TestMethod]
    public async Task MissingAssemblyOrManifest_AreKeyedErrors()
    {
        using var harness = new AlmHarness();
        var manifestPath = Write(harness.Dir, Manifest());

        var noAssembly = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, new PluginPushRequest(manifestPath, harness.Dir.Combine("x.dll"), AlmHarness.Lock(), false), CancellationToken.None));
        var noManifest = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, new PluginPushRequest(harness.Dir.Combine("none.json"), AssemblyPath, AlmHarness.Lock(), false), CancellationToken.None));

        Assert.AreEqual("registration.assembly.notFound", noAssembly.ErrorCode);
        Assert.AreEqual(harness.Dir.Combine("x.dll"), noAssembly.Argument("path"));
        Assert.AreEqual("solution.file.notFound", noManifest.ErrorCode);
        Assert.AreEqual(harness.Dir.Combine("none.json"), noManifest.Argument("path"));
    }

    [TestMethod]
    public async Task Apply_ExecutesThePlanInOneTransaction_UnderTheLock()
    {
        using var harness = new AlmHarness();
        Registered(harness, null, [], [], []);
        AnswerMessages(harness.Service);
        string? holder = null;
        harness.Service.ExecuteAsync(Arg.Any<ExecuteTransactionRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            holder = harness.Holder()?.Owner;
            return new ExecuteTransactionResponse();
        });

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None);

        Assert.IsTrue(result.Applied);
        Assert.AreEqual("agent-a", holder);
        Assert.IsNull(harness.Holder());
        var transaction = harness.Service.Executed<ExecuteTransactionRequest>().Single();
        Assert.IsFalse(transaction.ReturnResponses);
        var targets = transaction.Requests.Cast<CreateRequest>().Select(request => request.Target).ToArray();
        CollectionAssert.AreEqual(new[] { "pluginassembly", "plugintype", "sdkmessageprocessingstep", "sdkmessageprocessingstep", "sdkmessageprocessingstepimage" }, targets.Select(target => target.LogicalName).ToArray());
        CollectionAssert.AreEqual(new[] { AssemblyId, TypeId, CreateStepId, UpdateStepId, ImageId }, targets.Select(target => target.Id).ToArray());
        AssertAssembly(targets[0]);
        AssertType(targets[1]);
        AssertCreateStep(targets[2]);
        Assert.AreEqual(new EntityReference("sdkmessage", UpdateMessageId), targets[3]["sdkmessageid"]);
        Assert.AreEqual(new EntityReference("sdkmessagefilter", UpdateFilterId), targets[3]["sdkmessagefilterid"]);
        Assert.AreEqual("name,accountnumber", targets[3]["filteringattributes"]);
        AssertImage(targets[4]);
        var messages = harness.Service.Queries("sdkmessage").Single();
        CollectionAssert.AreEqual(new object[] { "Create", "Update" }, messages.Condition("name").Values);
        Assert.AreEqual(ConditionOperator.In, messages.Condition("name").Operator);
        CollectionAssert.AreEqual(new[] { "name" }, messages.ColumnSet.Columns);
        var filters = harness.Service.Queries("sdkmessagefilter").Single();
        CollectionAssert.AreEqual(new object[] { CreateMessageId, UpdateMessageId }, filters.Condition("sdkmessageid").Values);
        Assert.AreEqual(ConditionOperator.In, filters.Condition("sdkmessageid").Operator);
        CollectionAssert.AreEqual(new object[] { "account" }, filters.Condition("primaryobjecttypecode").Values);
        Assert.AreEqual(ConditionOperator.In, filters.Condition("primaryobjecttypecode").Operator);
        CollectionAssert.AreEqual(new[] { "sdkmessageid", "primaryobjecttypecode" }, filters.ColumnSet.Columns);
    }

    private static void AssertAssembly(Entity target)
    {
        Assert.AreEqual(AssemblyName, target["name"]);
        Assert.AreEqual(Convert.ToBase64String(Content), target["content"]);
        Assert.AreEqual(new OptionSetValue(0), target["sourcetype"]);
        Assert.AreEqual(new OptionSetValue(2), target["isolationmode"]);
        Assert.AreEqual(4, target.Attributes.Count);
    }

    private static void AssertType(Entity target)
    {
        Assert.AreEqual(new EntityReference("pluginassembly", AssemblyId), target["pluginassemblyid"]);
        Assert.AreEqual("Acme.Plugins.AccountPlugin", target["typename"]);
        Assert.AreEqual("Acme.Plugins.AccountPlugin", target["name"]);
        Assert.AreEqual("Acme.Plugins.AccountPlugin", target["friendlyname"]);
    }

    private static void AssertCreateStep(Entity target)
    {
        Assert.AreEqual("Account: create", target["name"]);
        Assert.AreEqual("Creates.", target["description"]);
        Assert.AreEqual(new EntityReference("plugintype", TypeId), target["eventhandler"]);
        Assert.AreEqual(new EntityReference("sdkmessage", CreateMessageId), target["sdkmessageid"]);
        Assert.AreEqual(new EntityReference("sdkmessagefilter", CreateFilterId), target["sdkmessagefilterid"]);
        Assert.AreEqual(new OptionSetValue(40), target["stage"]);
        Assert.AreEqual(new OptionSetValue(1), target["mode"]);
        Assert.AreEqual(5, target["rank"]);
        Assert.IsNull(target["filteringattributes"]);
        Assert.AreEqual(true, target["asyncautodelete"]);
        Assert.AreEqual(new OptionSetValue(0), target["supporteddeployment"]);
    }

    private static void AssertImage(Entity target)
    {
        Assert.AreEqual(new EntityReference("sdkmessageprocessingstep", UpdateStepId), target["sdkmessageprocessingstepid"]);
        Assert.AreEqual("PreImage", target["name"]);
        Assert.AreEqual("PreImage", target["entityalias"]);
        Assert.AreEqual(new OptionSetValue(0), target["imagetype"]);
        Assert.AreEqual("Target", target["messagepropertyname"]);
        Assert.AreEqual("name,accountnumber", target["attributes"]);
    }

    [TestMethod]
    public async Task Apply_UpdatesAndDeletes_UseTheRightRequests()
    {
        using var harness = new AlmHarness();
        var strayImage = Guid.Parse("40000000-0000-0000-0000-0000000000aa");
        var strayStep = new StepEntry(Guid.Parse("30000000-0000-0000-0000-0000000000ff"), "Stray", null, "Delete", "account", "preOperation", "synchronous", 1, null, false, "callingUser", null, null, []);
        Registered(
            harness,
            AssemblyRow(content: [9]),
            [TypeRow()],
            [StepRow(CreateStep(), rank: 9), StepRow(UpdateStep()), StepRow(strayStep)],
            [ImageRow(Image() with { Attributes = ["name"] }, UpdateStepId), ImageRow(Image(), UpdateStepId, strayImage)]);
        AnswerMessages(harness.Service);

        await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None);

        var requests = harness.Service.Executed<ExecuteTransactionRequest>().Single().Requests.ToArray();
        Assert.AreEqual(5, requests.Length);
        var assembly = ((UpdateRequest)requests[0]).Target;
        Assert.AreEqual(("pluginassembly", AssemblyId), (assembly.LogicalName, assembly.Id));
        Assert.AreEqual(new EntityReference("sdkmessageprocessingstep", strayStep.Id), ((DeleteRequest)requests[1]).Target);
        Assert.AreEqual(new EntityReference("sdkmessageprocessingstepimage", strayImage), ((DeleteRequest)requests[2]).Target);
        Assert.AreEqual(5, ((UpdateRequest)requests[3]).Target.GetAttributeValue<int>("rank"));
        Assert.AreEqual(("sdkmessageprocessingstepimage", ImageId), (((UpdateRequest)requests[4]).Target.LogicalName, ((UpdateRequest)requests[4]).Target.Id));
        var messages = harness.Service.Queries("sdkmessage").Single();
        CollectionAssert.AreEqual(new object[] { "Create" }, messages.Condition("name").Values);
    }

    [TestMethod]
    public async Task Apply_MessageOnlySteps_SkipTheFilterQuery()
    {
        using var harness = new AlmHarness();
        var step = CreateStep() with { Message = "Create", Table = null };
        Registered(harness, AssemblyRow(), [TypeRow()], [], []);
        AnswerMessages(harness.Service);

        await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(step), apply: true), CancellationToken.None);

        var target = ((CreateRequest)harness.Service.Executed<ExecuteTransactionRequest>().Single().Requests[0]).Target;
        Assert.IsNull(target["sdkmessagefilterid"]);
        Assert.AreEqual(0, harness.Service.Queries("sdkmessagefilter").Count);
    }

    [TestMethod]
    public async Task Apply_OnlyDeletes_ResolvesNoMessages()
    {
        using var harness = new AlmHarness();
        var stray = new StepEntry(Guid.Parse("30000000-0000-0000-0000-0000000000ff"), "Stray", null, "Delete", "account", "preOperation", "synchronous", 1, null, false, "callingUser", null, null, []);
        Registered(harness, AssemblyRow(), [TypeRow()], [StepRow(CreateStep()), StepRow(stray)], []);

        await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(CreateStep()), apply: true), CancellationToken.None);

        Assert.AreEqual(0, harness.Service.Queries("sdkmessage").Count);
        Assert.IsInstanceOfType<DeleteRequest>(harness.Service.Executed<ExecuteTransactionRequest>().Single().Requests.Single());
    }

    [TestMethod]
    public async Task Apply_UnknownMessage_FailsBeforeTheTransaction()
    {
        using var harness = new AlmHarness();
        Registered(harness, null, [], [], []);
        harness.Service.Answer("sdkmessage");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None));

        Assert.AreEqual("alm.plugin.messageUnknown", error.ErrorCode);
        Assert.AreEqual("Create", error.Argument("message"));
        Assert.AreEqual("account", error.Argument("table"));
        Assert.AreEqual(0, harness.Service.Executed<ExecuteTransactionRequest>().Count);
        Assert.AreEqual(0, harness.Service.Queries("sdkmessagefilter").Count);
    }

    [TestMethod]
    public async Task Apply_UnknownFilter_FailsBeforeTheTransaction()
    {
        using var harness = new AlmHarness();
        Registered(harness, null, [], [], []);
        harness.Service.Answer("sdkmessage", new Entity("sdkmessage", CreateMessageId) { ["name"] = "Create" }, new Entity("sdkmessage", UpdateMessageId) { ["name"] = "Update" });
        harness.Service.Answer("sdkmessagefilter", new Entity("sdkmessagefilter", CreateFilterId) { ["sdkmessageid"] = new EntityReference("sdkmessage", CreateMessageId), ["primaryobjecttypecode"] = "account" });

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None));

        Assert.AreEqual("Update", error.Argument("message"));
        Assert.AreEqual(0, harness.Service.Executed<ExecuteTransactionRequest>().Count);
    }

    [TestMethod]
    public async Task Apply_UnknownMessageOfAMessageOnlyStep_NamesTableNone()
    {
        using var harness = new AlmHarness();
        Registered(harness, AssemblyRow(), [TypeRow()], [], []);
        harness.Service.Answer("sdkmessage");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(CreateStep() with { Message = "acme_X", Table = null }), apply: true), CancellationToken.None));

        Assert.AreEqual("none", error.Argument("table"));
    }

    [TestMethod]
    public async Task Apply_NothingToDo_TakesNoLock()
    {
        using var harness = new AlmHarness();
        RegisteredAsManifest(harness);

        var result = await harness.Alm.PushPluginAsync(harness.Service, Request(harness, Manifest(), apply: true), CancellationToken.None);

        Assert.IsFalse(result.Applied);
        harness.Locks.DidNotReceive().Create(Arg.Any<Microsoft.PowerPlatform.Dataverse.Client.IOrganizationServiceAsync2>(), Arg.Any<string>());
    }
}

[TestClass]
public sealed class RegistrationModelTests
{
    [TestMethod]
    [DataRow("preValidation", 10)]
    [DataRow("preOperation", 20)]
    [DataRow("mainOperation", 30)]
    [DataRow("postOperation", 40)]
    public void Stages_AreThePlatformNumbers(string stage, int number) =>
        Assert.AreEqual(number, RegistrationState.FromManifest(Manifest(CreateStep() with { Stage = stage }), null).Steps[0].Stage);

    [TestMethod]
    [DataRow("pre", 0)]
    [DataRow("post", 1)]
    [DataRow("both", 2)]
    public void ImageTypes_AreThePlatformNumbers(string type, int number) =>
        Assert.AreEqual(number, RegistrationState.FromManifest(Manifest(UpdateStep() with { Images = [Image() with { Type = type }] }), null).Images[0].Type);

    [TestMethod]
    public void Rows_CarryTheManifestValues()
    {
        var state = RegistrationState.FromManifest(Manifest(), [1, 2]);

        Assert.AreEqual(new AssemblyRow(AssemblyId, AssemblyName, "1.0.0.0", "neutral", null, RegistrationState.Hash([1, 2])), state.Assembly);
        CollectionAssert.AreEqual(new[] { new TypeRow(TypeId, "Acme.Plugins.AccountPlugin") }, state.Types.ToArray());
        Assert.AreEqual(new StepRow(CreateStepId, TypeId, "Account: create", "Creates.", "Create", "account", 40, 1, 5, null, true), state.Steps[0]);
        Assert.AreEqual(new StepRow(UpdateStepId, TypeId, "Account: update", null, "Update", "account", 20, 0, 1, "name,accountnumber", false), state.Steps[1]);
        CollectionAssert.AreEqual(new[] { new ImageRow(ImageId, UpdateStepId, "PreImage", "PreImage", 0, "Target", "name,accountnumber") }, state.Images.ToArray());
        Assert.IsNull(RegistrationState.FromManifest(Manifest(), null).Assembly!.ContentHash);
    }

    [TestMethod]
    public void Hash_IsLowerCaseSha256() =>
        Assert.AreEqual("039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81", RegistrationState.Hash([1, 2, 3]));

    [TestMethod]
    public void JoinColumns_NoneIsNull()
    {
        Assert.IsNull(RegistrationState.JoinColumns(null));
        Assert.IsNull(RegistrationState.JoinColumns([]));
        Assert.AreEqual("a", RegistrationState.JoinColumns(["a"]));
    }

    [TestMethod]
    [DataRow("system", null, "runAs")]
    [DataRow("user", null, "runAs")]
    [DataRow("callingUser", "config", "configurationKey")]
    public void UnresolvableSettings_AreRefused(string runAs, string? configurationKey, string setting)
    {
        var step = CreateStep() with { RunAs = runAs, ConfigurationKey = configurationKey };

        var error = Assert.ThrowsExactly<D365Exception>(() => RegistrationState.FromManifest(Manifest(step), null));

        Assert.AreEqual("alm.plugin.settingUnsupported", error.ErrorCode);
        Assert.AreEqual("Account: create", error.Argument("step"));
        Assert.AreEqual(setting, error.Argument("setting"));
    }

    [TestMethod]
    public void PlanItem_Text_ListsFieldsOfUpdates()
    {
        var id = Guid.Parse("12345678-0000-0000-0000-000000000000");

        Assert.AreEqual("delete step S (12345678-0000-0000-0000-000000000000)", new PlanItem(PlanAction.Delete, "step", id, "S", []).ToString());
        Assert.AreEqual("update image I (12345678-0000-0000-0000-000000000000): a, b", new PlanItem(PlanAction.Update, "image", id, "I", ["a", "b"]).ToString());
    }
}
