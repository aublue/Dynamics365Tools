// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Tests;

[TestClass]
public sealed class PluginContextBuilderTests
{
    [TestMethod]
    public void Defaults_DescribeASynchronousPostOperationStep()
    {
        var context = new PluginContextBuilder().Build();

        Assert.AreEqual(string.Empty, context.MessageName);
        Assert.AreEqual((int)PluginStage.PostOperation, context.Stage);
        Assert.AreEqual(0, context.Mode);
        Assert.AreEqual(1, context.Depth);
        Assert.IsNull(context.ParentContext);
        Assert.AreEqual(string.Empty, context.PrimaryEntityName);
        Assert.IsFalse(context.IsInTransaction);
        Assert.AreEqual(0, context.InputParameters.Count);
        Assert.AreEqual(0, context.OutputParameters.Count);
        Assert.AreEqual(0, context.SharedVariables.Count);
        Assert.AreEqual(0, context.PreEntityImages.Count);
        Assert.AreEqual(0, context.PostEntityImages.Count);
    }

    [TestMethod]
    public void FakeContext_TextPropertiesStartEmpty()
    {
        var context = new FakePluginExecutionContext();

        Assert.AreEqual(string.Empty, context.MessageName);
        Assert.AreEqual(string.Empty, context.OrganizationName);
        Assert.AreEqual(string.Empty, context.PrimaryEntityName);
        Assert.AreEqual(string.Empty, context.SecondaryEntityName);
        Assert.AreEqual(string.Empty, context.InitiatingUserAgent);
        Assert.AreEqual(string.Empty, context.EnvironmentId);
        Assert.IsNotNull(context.OwningExtension);
    }

    [TestMethod]
    public void Defaults_IdsAreFilledAndDistinct()
    {
        var context = new PluginContextBuilder().Build();

        Guid[] ids =
        [
            context.UserId,
            context.BusinessUnitId,
            context.OrganizationId,
            context.CorrelationId,
            context.OperationId,
            context.RequestId!.Value,
        ];
        Assert.IsTrue(Array.TrueForAll(ids, id => id != Guid.Empty));
        Assert.HasCount(ids.Length, new System.Collections.Generic.HashSet<Guid>(ids));
        Assert.AreEqual(context.UserId, context.InitiatingUserId);
    }

    [TestMethod]
    public void Defaults_OperationCreatedOnIsUtcNow()
    {
        var before = DateTime.UtcNow;

        var context = new PluginContextBuilder().Build();

        Assert.AreEqual(DateTimeKind.Utc, context.OperationCreatedOn.Kind);
        Assert.IsTrue(context.OperationCreatedOn >= before);
        Assert.IsTrue(context.OperationCreatedOn <= DateTime.UtcNow);
    }

    [TestMethod]
    public void Message_Stage_Mode_AreApplied()
    {
        var context = new PluginContextBuilder()
            .Message("Update")
            .Stage(PluginStage.PreValidation)
            .Mode(ExecutionMode.Asynchronous)
            .Build();

        Assert.AreEqual("Update", context.MessageName);
        Assert.AreEqual(10, context.Stage);
        Assert.AreEqual(1, context.Mode);
    }

    [TestMethod]
    public void Stage_HasThePlatformNumbers()
    {
        Assert.AreEqual(10, (int)PluginStage.PreValidation);
        Assert.AreEqual(20, (int)PluginStage.PreOperation);
        Assert.AreEqual(30, (int)PluginStage.MainOperation);
        Assert.AreEqual(40, (int)PluginStage.PostOperation);
        Assert.AreEqual(0, (int)ExecutionMode.Synchronous);
        Assert.AreEqual(1, (int)ExecutionMode.Asynchronous);
        Assert.AreEqual(20, new PluginContextBuilder().Stage(PluginStage.PreOperation).Build().Stage);
    }

    [TestMethod]
    public void PrimaryEntityName_AndSecondaryEntityName_AreApplied()
    {
        var context = new PluginContextBuilder().PrimaryEntityName("contact").SecondaryEntityName("account").Build();

        Assert.AreEqual("contact", context.PrimaryEntityName);
        Assert.AreEqual("account", context.SecondaryEntityName);
    }

    [TestMethod]
    public void Entity_UsesTheEarlyBoundLogicalName()
    {
        var context = new PluginContextBuilder().Entity<Account>().Build();

        Assert.AreEqual(Account.EntityLogicalName, context.PrimaryEntityName);
    }

    [TestMethod]
    public void Target_Entity_SetsTargetNameAndId()
    {
        var account = new Account { Id = Guid.NewGuid(), Name = "Contoso" };

        var context = new PluginContextBuilder().Target(account).Build();

        Assert.AreSame(account, context.InputParameters["Target"]);
        Assert.AreEqual("account", context.PrimaryEntityName);
        Assert.AreEqual(account.Id, context.PrimaryEntityId);
    }

    [TestMethod]
    public void Target_Reference_SetsTargetNameAndId()
    {
        var reference = new EntityReference(Contact.EntityLogicalName, Guid.NewGuid());

        var context = new PluginContextBuilder().Target(reference).Build();

        Assert.AreSame(reference, context.InputParameters["Target"]);
        Assert.AreEqual("contact", context.PrimaryEntityName);
        Assert.AreEqual(reference.Id, context.PrimaryEntityId);
    }

    [TestMethod]
    public void Parameters_AndSharedVariables_AreApplied()
    {
        var context = new PluginContextBuilder()
            .InputParameter("Query", 1)
            .OutputParameter("Result", "done")
            .SharedVariable("Flag", true)
            .Build();

        Assert.AreEqual(1, context.InputParameters["Query"]);
        Assert.AreEqual("done", context.OutputParameters["Result"]);
        Assert.AreEqual(true, context.SharedVariables["Flag"]);
    }

    [TestMethod]
    public void Parameters_LaterValueReplacesEarlier()
    {
        var context = new PluginContextBuilder().InputParameter("Query", 1).InputParameter("Query", 2).Build();

        Assert.AreEqual(2, context.InputParameters["Query"]);
        Assert.AreEqual(1, context.InputParameters.Count);
    }

    [TestMethod]
    public void Images_AreStoredByNameAndTyped()
    {
        var pre = new Account { Name = "Before" };
        var post = new Contact();

        var context = new PluginContextBuilder().PreImage("PreImage", pre).PostImage("PostImage", post).Build();

        Assert.AreSame(pre, context.PreEntityImages["PreImage"]);
        Assert.AreSame(post, context.PostEntityImages["PostImage"]);
        Assert.HasCount(1, context.PreEntityImages);
        Assert.HasCount(1, context.PostEntityImages);
        Assert.AreSame(pre, context.PreEntityImagesCollection[0]["PreImage"]);
        Assert.AreSame(post, context.PostEntityImagesCollection[0]["PostImage"]);
        Assert.HasCount(1, context.PreEntityImagesCollection);
        Assert.HasCount(1, context.PostEntityImagesCollection);
    }

    [TestMethod]
    public void Identity_OptionsAreApplied()
    {
        var user = Guid.NewGuid();
        var initiating = Guid.NewGuid();
        var unit = Guid.NewGuid();
        var organization = Guid.NewGuid();
        var correlation = Guid.NewGuid();
        var created = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var context = new PluginContextBuilder()
            .UserId(user)
            .InitiatingUserId(initiating)
            .BusinessUnitId(unit)
            .OrganizationId(organization)
            .OrganizationName("contoso")
            .CorrelationId(correlation)
            .OperationCreatedOn(created)
            .IsInTransaction()
            .Build();

        Assert.AreEqual(user, context.UserId);
        Assert.AreEqual(initiating, context.InitiatingUserId);
        Assert.AreEqual(unit, context.BusinessUnitId);
        Assert.AreEqual(organization, context.OrganizationId);
        Assert.AreEqual("contoso", context.OrganizationName);
        Assert.AreEqual(correlation, context.CorrelationId);
        Assert.AreEqual(created, context.OperationCreatedOn);
        Assert.IsTrue(context.IsInTransaction);
    }

    [TestMethod]
    public void IsInTransaction_CanBeSwitchedOffAgain()
    {
        var context = new PluginContextBuilder().IsInTransaction().IsInTransaction(false).Build();

        Assert.IsFalse(context.IsInTransaction);
    }

    [TestMethod]
    public void Depth_ExplicitValueWins()
    {
        Assert.AreEqual(7, new PluginContextBuilder().Depth(7).Build().Depth);
    }

    [TestMethod]
    public void ParentContext_Instance_IsLinkedAndDeepensTheChain()
    {
        var parent = new PluginContextBuilder().Message("Create").Depth(3).Build();

        var context = new PluginContextBuilder().ParentContext(parent).Build();

        Assert.AreSame(parent, context.ParentContext);
        Assert.AreEqual(4, context.Depth);
        Assert.AreEqual(parent.CorrelationId, context.CorrelationId);
    }

    [TestMethod]
    public void ParentContext_ExplicitDepthAndCorrelationWinOverTheParent()
    {
        var parent = new PluginContextBuilder().Depth(3).Build();
        var correlation = Guid.NewGuid();

        var context = new PluginContextBuilder().ParentContext(parent).Depth(9).CorrelationId(correlation).Build();

        Assert.AreEqual(9, context.Depth);
        Assert.AreEqual(correlation, context.CorrelationId);
    }

    [TestMethod]
    public void ParentContext_NestedBuilders_FormAChain()
    {
        var context = new PluginContextBuilder()
            .Message("Update")
            .ParentContext(parent => parent
                .Message("Create")
                .ParentContext(grandParent => grandParent.Message("Delete")))
            .Build();

        Assert.AreEqual(3, context.Depth);
        Assert.AreEqual("Create", context.ParentContext!.MessageName);
        Assert.AreEqual(2, context.ParentContext.Depth);
        Assert.AreEqual("Delete", context.ParentContext.ParentContext!.MessageName);
        Assert.AreEqual(1, context.ParentContext.ParentContext.Depth);
        Assert.IsNull(context.ParentContext.ParentContext.ParentContext);
        Assert.AreEqual(context.CorrelationId, context.ParentContext.ParentContext.CorrelationId);
    }

    [TestMethod]
    public void Configure_ChangesAnyValue()
    {
        var context = new PluginContextBuilder()
            .Configure(c => c.IsApplicationUser = true)
            .Configure(c => c.TenantId = Guid.Empty)
            .Build();

        Assert.IsTrue(context.IsApplicationUser);
    }

    [TestMethod]
    public void Build_CalledTwice_ReturnsIndependentContexts()
    {
        var builder = new PluginContextBuilder().Message("Create").InputParameter("Query", 1);

        var first = builder.Build();
        first.InputParameters["Query"] = 5;
        var second = builder.Build();

        Assert.AreNotSame(first, second);
        Assert.AreEqual("Create", second.MessageName);
        Assert.AreEqual(1, second.InputParameters["Query"]);
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        var builder = new PluginContextBuilder();

        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Message(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.PrimaryEntityName(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.SecondaryEntityName(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.OrganizationName(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Target((Entity)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Target((EntityReference)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.InputParameter(null!, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.OutputParameter(null!, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.SharedVariable(null!, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.PreImage(null!, new Account()));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.PreImage<Account>("n", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.PostImage(null!, new Account()));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.PostImage<Account>("n", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.ParentContext((IPluginExecutionContext)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.ParentContext((Action<PluginContextBuilder>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Configure(null!));
    }
}
