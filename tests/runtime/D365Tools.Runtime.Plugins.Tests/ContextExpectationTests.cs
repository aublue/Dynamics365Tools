// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using TestStage = D365Tools.Testing.PluginStage;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class ContextExpectationTests
{
    private static FakePluginExecutionContext Update() => Contexts.AccountUpdate().Build();

    private static void AssertFails(Func<ContextExpectation, ContextExpectation> rules, FakePluginExecutionContext context, string key)
    {
        var expectation = rules(context.Expect());
        var exception = Errors.Capture(expectation.Validate);
        Assert.AreEqual(key, exception.ErrorCode);
    }

    [TestMethod]
    public void Expect_NullContext_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ContextExpectationExtensions.Expect(null!));
    }

    [TestMethod]
    public void Validate_WithoutRules_Passes()
    {
        Update().Expect().Validate();
        Assert.IsTrue(Update().Expect().ShouldRun());
    }

    [TestMethod]
    public void Message_Matching_Passes()
    {
        Update().Expect().Message(PluginMessage.Update).Validate();
        Update().Expect().Message(PluginMessage.Create, PluginMessage.Update).Validate();
    }

    [TestMethod]
    public void Message_Other_FailsWithExpectedAndActual()
    {
        var exception = Errors.Capture(() => Update().Expect().Message(PluginMessage.Create, PluginMessage.Delete).Validate());

        Assert.AreEqual("plugin.expect.message", exception.ErrorCode);
        Assert.AreEqual("Create, Delete", Errors.Argument(exception, "expected"));
        Assert.AreEqual("Update", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void Message_CustomApiName_ComparesExactly()
    {
        var context = new PluginContextBuilder().Message("acme_CalculateScore").Build();

        context.Expect().Message("acme_CalculateScore").Validate();
        AssertFails(e => e.Message("acme_calculatescore"), context, "plugin.expect.message");
    }

    [TestMethod]
    public void Message_NoNames_IsAnArgumentError()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => Update().Expect().Message());
        StringAssert.StartsWith(exception.Message, "State at least one value.");
        Assert.ThrowsExactly<ArgumentNullException>(() => Update().Expect().Message(null!));
    }

    [TestMethod]
    public void Stage_Matching_Passes()
    {
        Update().Expect().Stage(PluginStage.PreOperation).Validate();
        Update().Expect().Stage(PluginStage.PreValidation, PluginStage.PreOperation).Validate();
    }

    [TestMethod]
    public void Stage_Other_FailsWithNames()
    {
        var exception = Errors.Capture(() => Update().Expect().Stage(PluginStage.PostOperation, PluginStage.MainOperation).Validate());

        Assert.AreEqual("plugin.expect.stage", exception.ErrorCode);
        Assert.AreEqual("PostOperation, MainOperation", Errors.Argument(exception, "expected"));
        Assert.AreEqual("PreOperation", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void Stage_NoStages_IsAnArgumentError()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Update().Expect().Stage());
    }

    [TestMethod]
    public void Mode_Matching_Passes()
    {
        Update().Expect().Mode(PluginMode.Synchronous).Validate();
        Contexts.AccountUpdate().Mode(ExecutionMode.Asynchronous).Build().Expect().Mode(PluginMode.Asynchronous).Validate();
    }

    [TestMethod]
    public void Mode_Other_FailsWithNames()
    {
        var exception = Errors.Capture(() => Update().Expect().Mode(PluginMode.Asynchronous).Validate());

        Assert.AreEqual("plugin.expect.mode", exception.ErrorCode);
        Assert.AreEqual("Asynchronous", Errors.Argument(exception, "expected"));
        Assert.AreEqual("Synchronous", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void Entity_Matching_Passes()
    {
        Update().Expect().Entity<Account>().Validate();
    }

    [TestMethod]
    public void Entity_Other_FailsWithLogicalNames()
    {
        var exception = Errors.Capture(() => Update().Expect().Entity<Contact>().Validate());

        Assert.AreEqual("plugin.expect.entity", exception.ErrorCode);
        Assert.AreEqual("contact", Errors.Argument(exception, "expected"));
        Assert.AreEqual("account", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void HasTarget_RowOrReference_Passes()
    {
        Update().Expect().HasTarget().Validate();
        new PluginContextBuilder().Target(new EntityReference(Account.EntityLogicalName, Guid.NewGuid())).Build()
            .Expect().HasTarget().Validate();
    }

    [TestMethod]
    public void HasTarget_MissingOrNull_Fails()
    {
        AssertFails(e => e.HasTarget(), new PluginContextBuilder().Build(), "plugin.expect.target");
        AssertFails(e => e.HasTarget(), new PluginContextBuilder().InputParameter("Target", null).Build(), "plugin.expect.target");
    }

    [TestMethod]
    public void HasPreImage_DefaultAndNamed()
    {
        var context = Contexts.AccountUpdate().PreImage(AccountImages.Full, new Account()).Build();

        context.Expect().HasPreImage().HasPreImage(AccountImages.Full).Validate();
        var exception = Errors.Capture(() => context.Expect().HasPreImage("Other").Validate());
        Assert.AreEqual("plugin.expect.preImage", exception.ErrorCode);
        Assert.AreEqual("Other", Errors.Argument(exception, "name"));
    }

    [TestMethod]
    public void HasPreImage_NullImage_Fails()
    {
        var context = new PluginContextBuilder().Configure(c => c.PreEntityImages[PluginImages.PreImage] = null!).Build();

        AssertFails(e => e.HasPreImage(), context, "plugin.expect.preImage");
        Assert.ThrowsExactly<ArgumentNullException>(() => context.Expect().HasPreImage(null!));
    }

    [TestMethod]
    public void HasPostImage_DefaultAndNamed()
    {
        var context = Contexts.AccountUpdate().PostImage(PluginImages.PostImage, new Account()).Build();

        context.Expect().HasPostImage().Validate();
        var exception = Errors.Capture(() => context.Expect().HasPostImage(AccountImages.Full).Validate());
        Assert.AreEqual("plugin.expect.postImage", exception.ErrorCode);
        Assert.AreEqual(AccountImages.Full, Errors.Argument(exception, "name"));
        AssertFails(e => e.HasPostImage(), Update(), "plugin.expect.postImage");
        Assert.ThrowsExactly<ArgumentNullException>(() => context.Expect().HasPostImage(null!));
    }

    [TestMethod]
    public void HasPostImage_NullImage_Fails()
    {
        var context = new PluginContextBuilder().Configure(c => c.PostEntityImages[PluginImages.PostImage] = null!).Build();

        AssertFails(e => e.HasPostImage(), context, "plugin.expect.postImage");
    }

    [TestMethod]
    public void MaxDepth_AtOrBelow_Passes()
    {
        Contexts.AccountUpdate().Depth(2).Build().Expect().MaxDepth(2).Validate();
        Contexts.AccountUpdate().Depth(1).Build().Expect().MaxDepth(2).Validate();
    }

    [TestMethod]
    public void MaxDepth_Above_FailsAsCondition()
    {
        var context = Contexts.AccountUpdate().Depth(3).Build();

        var exception = Errors.Capture(() => context.Expect().MaxDepth(2).Validate());
        Assert.AreEqual("plugin.expect.depth", exception.ErrorCode);
        Assert.AreEqual(2, Errors.Argument(exception, "maximum"));
        Assert.AreEqual(3, Errors.Argument(exception, "actual"));
        Assert.IsFalse(context.Expect().MaxDepth(2).ShouldRun());
    }

    [TestMethod]
    public void MaxDepth_BelowOne_IsAnArgumentError()
    {
        Update().Expect().MaxDepth(1).Validate();
        var exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Update().Expect().MaxDepth(0));
        StringAssert.StartsWith(exception.Message, "The maximum depth is at least 1.");
    }

    [TestMethod]
    public void ChangedAny_OneColumnInTarget_Passes()
    {
        Update().Expect().ChangedAny(Account.Fields.AccountNumber, Account.Fields.Name).Validate();
    }

    [TestMethod]
    public void ChangedAny_NoColumnInTarget_FailsAsCondition()
    {
        var context = Update();

        var exception = Errors.Capture(() => context.Expect().ChangedAny(Account.Fields.AccountNumber, Account.Fields.Description).Validate());
        Assert.AreEqual("plugin.expect.changedAny", exception.ErrorCode);
        Assert.AreEqual("accountnumber, description", Errors.Argument(exception, "columns"));
        Assert.IsFalse(context.Expect().ChangedAny(Account.Fields.AccountNumber).ShouldRun());
    }

    [TestMethod]
    public void ChangedAny_TargetIsReference_IsNotChanged()
    {
        var context = new PluginContextBuilder().Target(new EntityReference(Account.EntityLogicalName, Guid.NewGuid())).Build();

        Assert.IsFalse(context.Expect().ChangedAny(Account.Fields.Name).ShouldRun());
    }

    [TestMethod]
    public void ChangedAny_WithoutTarget_IsARegistrationError()
    {
        var context = new PluginContextBuilder().Build();

        var exception = Errors.Capture(() => context.Expect().ChangedAny(Account.Fields.Name).ShouldRun());
        Assert.AreEqual("plugin.expect.target", exception.ErrorCode);
        Assert.ThrowsExactly<ArgumentException>(() => context.Expect().ChangedAny());
    }

    [TestMethod]
    public void ChangedAll_AllColumnsInTarget_Passes()
    {
        var target = new Account { Id = Guid.NewGuid(), Name = "n", AccountNumber = "1" };

        Contexts.AccountUpdate(target).Build().Expect().ChangedAll(Account.Fields.Name, Account.Fields.AccountNumber).Validate();
    }

    [TestMethod]
    public void ChangedAll_OneColumnMissing_FailsAsCondition()
    {
        var context = Update();

        var exception = Errors.Capture(() => context.Expect().ChangedAll(Account.Fields.Name, Account.Fields.AccountNumber).Validate());
        Assert.AreEqual("plugin.expect.changedAll", exception.ErrorCode);
        Assert.AreEqual("name, accountnumber", Errors.Argument(exception, "columns"));
        Assert.IsFalse(context.Expect().ChangedAll(Account.Fields.Name, Account.Fields.AccountNumber).ShouldRun());
    }

    [TestMethod]
    public void ChangedAll_WithoutTarget_IsARegistrationError()
    {
        var context = new PluginContextBuilder().Build();

        AssertFails(e => e.ChangedAll(Account.Fields.Name), context, "plugin.expect.target");
        Assert.ThrowsExactly<ArgumentException>(() => context.Expect().ChangedAll());
    }

    [TestMethod]
    public void NotReentrant_NoParent_PassesAndMarksTheContext()
    {
        var context = Update();

        Assert.IsTrue(context.Expect().NotReentrant("scope").ShouldRun());

        Assert.AreEqual(true, context.SharedVariables["D365Tools.Running.scope"]);
    }

    [TestMethod]
    public void NotReentrant_ParentChainCarriesMarker_FailsAsCondition()
    {
        var root = Update();
        root.Expect().NotReentrant("scope").Validate();
        var middle = new PluginContextBuilder().ParentContext(root).Build();
        var child = Contexts.AccountUpdate().ParentContext(middle).Build();

        Assert.IsFalse(child.Expect().NotReentrant("scope").ShouldRun());
        Assert.IsFalse(child.SharedVariables.ContainsKey("D365Tools.Running.scope"));
        Assert.AreEqual("plugin.expect.reentrant", Errors.Capture(() => child.Expect().NotReentrant("scope").Validate()).ErrorCode);
    }

    [TestMethod]
    public void NotReentrant_OtherScopeInParent_Passes()
    {
        var parent = Update();
        parent.Expect().NotReentrant("other").Validate();
        var child = Contexts.AccountUpdate().ParentContext(parent).Build();

        child.Expect().NotReentrant("scope").Validate();

        Assert.IsTrue(child.SharedVariables.ContainsKey("D365Tools.Running.scope"));
    }

    [TestMethod]
    public void NotReentrant_MarkerInOwnContextOnly_Passes()
    {
        var context = Contexts.AccountUpdate().SharedVariable("D365Tools.Running.scope", true).Build();

        Assert.IsTrue(context.Expect().NotReentrant("scope").ShouldRun());
    }

    [TestMethod]
    public void NotReentrant_DefaultScope_IsTheRegisteredStep()
    {
        var step = new EntityReference("sdkmessageprocessingstep", Guid.NewGuid());
        var parent = Contexts.AccountUpdate().Configure(c => c.OwningExtension = step).Build();
        parent.Expect().NotReentrant().Validate();
        var sameStep = Contexts.AccountUpdate().Configure(c => c.OwningExtension = step).ParentContext(parent).Build();
        var otherStep = Contexts.AccountUpdate().ParentContext(parent).Build();

        Assert.IsTrue(parent.SharedVariables.ContainsKey("D365Tools.Running." + step.Id));
        Assert.IsFalse(sameStep.Expect().NotReentrant().ShouldRun());
        Assert.IsTrue(otherStep.Expect().NotReentrant().ShouldRun());
    }

    [TestMethod]
    public void NotReentrant_NoOwningExtension_UsesEmptyStepId()
    {
        var context = Contexts.AccountUpdate().Configure(c => c.OwningExtension = null!).Build();

        context.Expect().NotReentrant().Validate();

        Assert.IsTrue(context.SharedVariables.ContainsKey("D365Tools.Running." + Guid.Empty));
    }

    [TestMethod]
    public void NotReentrant_EmptyScope_IsAnArgumentError()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Update().Expect().NotReentrant(string.Empty));
    }

    [TestMethod]
    public void FailedRun_DoesNotMarkTheContext()
    {
        var context = Update();

        Assert.IsFalse(context.Expect().NotReentrant("scope").ChangedAny(Account.Fields.Description).ShouldRun());
        Errors.Capture(() => context.Expect().NotReentrant("scope").ChangedAny(Account.Fields.Description).Validate());
        Errors.Capture(() => context.Expect().NotReentrant("scope").Stage(PluginStage.PostOperation).ShouldRun());

        Assert.AreEqual(0, context.SharedVariables.Count);
    }

    [TestMethod]
    public void Validate_ReportsTheFirstFailedRequirementInOrder()
    {
        var context = Update();

        var exception = Errors.Capture(() => context.Expect()
            .Message(PluginMessage.Update)
            .Stage(PluginStage.PostOperation)
            .Entity<Contact>()
            .Validate());

        Assert.AreEqual("plugin.expect.stage", exception.ErrorCode);
    }

    [TestMethod]
    public void Validate_RequirementsBeforeConditions()
    {
        var context = Contexts.AccountUpdate().Depth(5).Build();

        var exception = Errors.Capture(() => context.Expect().MaxDepth(1).Entity<Contact>().Validate());
        Assert.AreEqual("plugin.expect.entity", exception.ErrorCode);
        var fromShouldRun = Errors.Capture(() => context.Expect().MaxDepth(1).Entity<Contact>().ShouldRun());
        Assert.AreEqual("plugin.expect.entity", fromShouldRun.ErrorCode);
    }

    [TestMethod]
    public void Validate_ReportsTheFirstFailedConditionInOrder()
    {
        var context = Contexts.AccountUpdate().Depth(5).Build();

        var exception = Errors.Capture(() => context.Expect().ChangedAll(Account.Fields.Description).MaxDepth(1).Validate());

        Assert.AreEqual("plugin.expect.changedAll", exception.ErrorCode);
    }

    [TestMethod]
    public void FullChain_PassesForAMatchingContext()
    {
        var context = Contexts.AccountUpdate().Stage(TestStage.PreOperation).Build();

        context.Expect()
            .Message(PluginMessage.Update)
            .Stage(PluginStage.PreOperation)
            .Mode(PluginMode.Synchronous)
            .Entity<Account>()
            .MaxDepth(1)
            .HasTarget()
            .HasPreImage(AccountImages.PreImage)
            .ChangedAny(Account.Fields.Name, Account.Fields.AccountNumber)
            .Validate();
    }
}
