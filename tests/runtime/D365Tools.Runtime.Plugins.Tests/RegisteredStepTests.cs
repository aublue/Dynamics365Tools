// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Acme.Model;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using TestStage = D365Tools.Testing.PluginStage;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class RegisteredStepTests
{
    private static readonly RegisteredStep UpdateStep =
        new RegisteredStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation, PluginMode.Synchronous, preImages: [PluginImages.PreImage]);

    private static FakePluginExecutionContext Update() => Contexts.AccountUpdate().Build();

    [TestMethod]
    public void Constructor_KeepsTheDeclaration()
    {
        var step = new RegisteredStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PostOperation, PluginMode.Asynchronous, ["Before"], ["After", "Full"]);

        Assert.AreEqual(PluginMessage.Update, step.Message);
        Assert.AreEqual(Account.EntityLogicalName, step.Table);
        Assert.AreEqual(PluginStage.PostOperation, step.Stage);
        Assert.AreEqual(PluginMode.Asynchronous, step.Mode);
        CollectionAssert.AreEqual(new[] { "Before" }, (System.Collections.ICollection)step.PreImages);
        CollectionAssert.AreEqual(new[] { "After", "Full" }, (System.Collections.ICollection)step.PostImages);
    }

    [TestMethod]
    public void Constructor_EmptyTableAndNoImages_MeanAnyTableAndNoImages()
    {
        var step = new RegisteredStep(PluginMessage.Associate, string.Empty, PluginStage.PostOperation, PluginMode.Synchronous);

        Assert.IsNull(step.Table);
        Assert.AreEqual(0, step.PreImages.Count);
        Assert.AreEqual(0, step.PostImages.Count);
    }

    [TestMethod]
    public void Constructor_WithoutMessage_IsAnArgumentError()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new RegisteredStep(string.Empty, null, PluginStage.PostOperation, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RegisteredStep(null!, null, PluginStage.PostOperation, null));
    }

    [TestMethod]
    public void CustomApi_IsTheMainOperationForAnyTableAndMode()
    {
        var step = RegisteredStep.CustomApi("acme_Calculate");

        Assert.AreEqual("acme_Calculate", step.Message);
        Assert.IsNull(step.Table);
        Assert.AreEqual(PluginStage.MainOperation, step.Stage);
        Assert.IsNull(step.Mode);
        Assert.AreEqual("acme_Calculate * MainOperation *", step.ToString());
    }

    [TestMethod]
    public void ToString_NamesMessageTableStageAndMode()
    {
        Assert.AreEqual("Update account PreOperation Synchronous", UpdateStep.ToString());
    }

    [TestMethod]
    public void Describe_NamesTheContext_AndLeavesOutAMissingTable()
    {
        var associate = new PluginContextBuilder().Message(PluginMessage.Associate).Mode(ExecutionMode.Asynchronous).Build();

        Assert.AreEqual("Update account PreOperation Synchronous", RegisteredStep.Describe(Update()));
        Assert.AreEqual("Associate PostOperation Asynchronous", RegisteredStep.Describe(associate));
        Assert.ThrowsExactly<ArgumentNullException>(() => RegisteredStep.Describe(null!));
    }

    [TestMethod]
    public void Matches_SameMessageTableStageAndMode()
    {
        Assert.IsTrue(UpdateStep.Matches(Update()));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpdateStep.Matches(null!));
    }

    [TestMethod]
    [DataRow("Create", "account", 20, 0)]
    [DataRow("update", "account", 20, 0)]
    [DataRow("Update", "contact", 20, 0)]
    [DataRow("Update", "account", 10, 0)]
    [DataRow("Update", "account", 20, 1)]
    public void Matches_AnyDifference_DoesNotMatch(string message, string table, int stage, int mode)
    {
        var context = Update();
        context.MessageName = message;
        context.PrimaryEntityName = table;
        context.Stage = stage;
        context.Mode = mode;

        Assert.IsFalse(UpdateStep.Matches(context));
    }

    [TestMethod]
    public void Matches_WithoutTableOrMode_AcceptsAnyTableAndMode()
    {
        var step = new RegisteredStep(PluginMessage.Update, null, PluginStage.PreOperation, null);
        var context = Update();
        context.PrimaryEntityName = "contact";
        context.Mode = (int)PluginMode.Asynchronous;

        Assert.IsTrue(step.Matches(context));
    }

    [TestMethod]
    public void Registered_MatchingStepWithItsImages_Passes()
    {
        Update().Expect().Registered([UpdateStep]).Validate();
    }

    [TestMethod]
    public void Registered_NoMatchingStep_FailsWithTheDeclaredAndTheActualStep()
    {
        var create = new RegisteredStep(PluginMessage.Create, Account.EntityLogicalName, PluginStage.PostOperation, PluginMode.Synchronous);
        var api = RegisteredStep.CustomApi("acme_Calculate");

        var exception = Errors.Capture(() => Update().Expect().Registered([create, api]).Validate());

        Assert.AreEqual("plugin.expect.step", exception.ErrorCode);
        Assert.AreEqual("Create account PostOperation Synchronous; acme_Calculate * MainOperation *", Errors.Argument(exception, "expected"));
        Assert.AreEqual("Update account PreOperation Synchronous", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void Registered_MissingPreImage_FailsWithItsName()
    {
        var step = new RegisteredStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation, PluginMode.Synchronous, [PluginImages.PreImage, "Full"]);

        var exception = Errors.Capture(() => Update().Expect().Registered([step]).Validate());

        Assert.AreEqual("plugin.expect.preImage", exception.ErrorCode);
        Assert.AreEqual("Full", Errors.Argument(exception, "name"));
    }

    [TestMethod]
    public void Registered_NullImage_CountsAsMissing()
    {
        var context = Update();
        context.PreEntityImages[PluginImages.PreImage] = null;

        var exception = Errors.Capture(() => context.Expect().Registered([UpdateStep]).Validate());

        Assert.AreEqual("plugin.expect.preImage", exception.ErrorCode);
    }

    [TestMethod]
    public void Registered_PostImages_AreCheckedAfterThePreImages()
    {
        var step = new RegisteredStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation, PluginMode.Synchronous, [PluginImages.PreImage], [PluginImages.PostImage]);
        var context = Update();

        var exception = Errors.Capture(() => context.Expect().Registered([step]).Validate());
        context.PostEntityImages[PluginImages.PostImage] = new Account();

        Assert.AreEqual("plugin.expect.postImage", exception.ErrorCode);
        Assert.AreEqual(PluginImages.PostImage, Errors.Argument(exception, "name"));
        context.Expect().Registered([step]).Validate();
    }

    [TestMethod]
    public void Registered_SecondMatchingStepWithItsImages_Passes()
    {
        var withImage = new RegisteredStep(PluginMessage.Update, null, PluginStage.PreOperation, null, ["Full"]);

        Update().Expect().Registered([withImage, UpdateStep]).Validate();
    }

    [TestMethod]
    public void Registered_NoMatchingStepHasItsImages_ReportsTheFirst()
    {
        var first = new RegisteredStep(PluginMessage.Update, null, PluginStage.PreOperation, null, ["First"]);
        var second = new RegisteredStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation, PluginMode.Synchronous, ["Second"]);

        var exception = Errors.Capture(() => Update().Expect().Registered([first, second]).Validate());

        Assert.AreEqual("First", Errors.Argument(exception, "name"));
    }

    [TestMethod]
    public void Registered_IsARequirement_SoShouldRunThrows()
    {
        var create = new RegisteredStep(PluginMessage.Create, Account.EntityLogicalName, PluginStage.PreOperation, PluginMode.Synchronous);

        var exception = Errors.Capture(() => Update().Expect().Registered([create]).ShouldRun());

        Assert.AreEqual("plugin.expect.step", exception.ErrorCode);
    }

    [TestMethod]
    public void Registered_NoSteps_IsAnArgumentError()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Update().Expect().Registered([]));
        Assert.ThrowsExactly<ArgumentNullException>(() => Update().Expect().Registered(null!));
    }

    [TestMethod]
    public void PluginBase_RegisteredContext_RunsTheLogic()
    {
        var result = PluginRunner.Execute<RegisteredPlugin>(Update());

        result.ThrowIfFailed();
        Assert.IsTrue(result.Provider.Context.SharedVariables.ContainsKey(RegisteredPlugin.Ran));
    }

    [TestMethod]
    public void PluginBase_OtherContext_FailsBeforeTheLogic()
    {
        var context = Contexts.AccountUpdate().Stage(TestStage.PostOperation).Build();

        var result = PluginRunner.Execute<RegisteredPlugin>(context);

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        StringAssert.EndsWith(result.Exception.Message, "(plugin.expect.step)", StringComparison.Ordinal);
        Assert.IsFalse(context.SharedVariables.ContainsKey(RegisteredPlugin.Ran));
    }

    [TestMethod]
    public void PluginBase_OptedOut_RunsTheLogicInAnyContext()
    {
        var context = Contexts.AccountUpdate().Stage(TestStage.PostOperation).Build();

        PluginRunner.Execute<OptedOutPlugin>(context).ThrowIfFailed();

        Assert.IsTrue(context.SharedVariables.ContainsKey(RegisteredPlugin.Ran));
    }

    /// <summary>A plug-in with the override in the shape the registration check generator writes.</summary>
    internal class RegisteredPlugin : PluginBase
    {
        public const string Ran = "ran";

        protected override IReadOnlyList<RegisteredStep> RegisteredSteps => [UpdateStep];

        protected override void Execute(PluginExecution execution)
        {
            execution.Context.SharedVariables[Ran] = true;
        }
    }

    internal sealed class OptedOutPlugin : RegisteredPlugin
    {
        protected override bool CheckRegistration => false;
    }
}
