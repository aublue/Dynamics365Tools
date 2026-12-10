// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class RegistrationAttributeTests
{
    [TestMethod]
    public void PluginStep_TableBound_KeepsArgumentsAndDefaults()
    {
        var step = new PluginStepAttribute(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation);

        Assert.AreEqual(PluginMessage.Update, step.Message);
        Assert.AreEqual(Account.EntityLogicalName, step.Table);
        Assert.AreEqual(PluginStage.PreOperation, step.Stage);
        Assert.AreEqual(PluginMode.Synchronous, step.Mode);
        Assert.AreEqual(1, step.ExecutionOrder);
        Assert.IsNull(step.FilteringAttributes);
        Assert.IsNull(step.Name);
        Assert.IsNull(step.Description);
        Assert.IsFalse(step.AsyncAutoDelete);
        Assert.AreEqual(PluginRunAs.CallingUser, step.RunAs);
        Assert.IsNull(step.RunAsUserKey);
        Assert.IsNull(step.ConfigurationKey);
    }

    [TestMethod]
    public void PluginStep_MessageOnly_HasNoTable()
    {
        var step = new PluginStepAttribute("acme_Calculate", PluginStage.PostOperation, PluginMode.Asynchronous);

        Assert.AreEqual("acme_Calculate", step.Message);
        Assert.IsNull(step.Table);
        Assert.AreEqual(PluginStage.PostOperation, step.Stage);
        Assert.AreEqual(PluginMode.Asynchronous, step.Mode);
    }

    [TestMethod]
    public void PluginStep_NamedArguments_AreKept()
    {
        var step = new PluginStepAttribute(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PostOperation, PluginMode.Asynchronous)
        {
            ExecutionOrder = 5,
            FilteringAttributes = [Account.Fields.Name],
            Name = "step",
            Description = "text",
            AsyncAutoDelete = true,
            RunAs = PluginRunAs.User,
            RunAsUserKey = "integration",
            ConfigurationKey = "config",
        };

        Assert.AreEqual(PluginMode.Asynchronous, step.Mode);
        Assert.AreEqual(5, step.ExecutionOrder);
        CollectionAssert.AreEqual(new[] { Account.Fields.Name }, step.FilteringAttributes);
        Assert.AreEqual("step", step.Name);
        Assert.AreEqual("text", step.Description);
        Assert.IsTrue(step.AsyncAutoDelete);
        Assert.AreEqual(PluginRunAs.User, step.RunAs);
        Assert.AreEqual("integration", step.RunAsUserKey);
        Assert.AreEqual("config", step.ConfigurationKey);
    }

    [TestMethod]
    public void PluginImage_KeepsArguments()
    {
        var image = new PluginImageAttribute(PluginImages.PreImage, PluginImageType.Pre, Account.Fields.Name, Account.Fields.AccountNumber);

        Assert.AreEqual(PluginImages.PreImage, image.Name);
        Assert.AreEqual(PluginImageType.Pre, image.Type);
        CollectionAssert.AreEqual(new[] { Account.Fields.Name, Account.Fields.AccountNumber }, image.Attributes);
        Assert.IsNull(image.Step);
        Assert.AreEqual("only", new PluginImageAttribute(PluginImages.PostImage, PluginImageType.Post) { Step = "only" }.Step);
    }

    [TestMethod]
    public void CustomApi_KeepsArgumentsAndDefaults()
    {
        var api = new CustomApiAttribute("acme_Calculate");

        Assert.AreEqual("acme_Calculate", api.UniqueName);
        Assert.AreEqual(CustomApiBindingType.Global, api.BindingType);
        Assert.AreEqual(CustomApiStepType.None, api.AllowedStepType);
        Assert.IsNull(api.BoundTable);
        Assert.IsNull(api.DisplayName);
        Assert.IsNull(api.Description);
        Assert.IsNull(api.ExecutePrivilegeName);
        Assert.IsFalse(api.IsFunction);
        Assert.IsFalse(api.IsPrivate);
    }

    [TestMethod]
    public void CustomApi_NamedArguments_AreKept()
    {
        var api = new CustomApiAttribute("acme_Calculate")
        {
            BindingType = CustomApiBindingType.Entity,
            BoundTable = Account.EntityLogicalName,
            DisplayName = "Calculate",
            Description = "Calculates",
            IsFunction = true,
            IsPrivate = true,
            AllowedStepType = CustomApiStepType.SyncAndAsync,
            ExecutePrivilegeName = "prvCalculate",
        };

        Assert.AreEqual(CustomApiBindingType.Entity, api.BindingType);
        Assert.AreEqual(Account.EntityLogicalName, api.BoundTable);
        Assert.AreEqual("Calculate", api.DisplayName);
        Assert.AreEqual("Calculates", api.Description);
        Assert.IsTrue(api.IsFunction);
        Assert.IsTrue(api.IsPrivate);
        Assert.AreEqual(CustomApiStepType.SyncAndAsync, api.AllowedStepType);
        Assert.AreEqual("prvCalculate", api.ExecutePrivilegeName);
    }

    [TestMethod]
    public void CustomApiParameters_KeepArguments()
    {
        var parameter = new CustomApiRequestParameterAttribute("Target", CustomApiParameterType.EntityReference)
        {
            IsOptional = true,
            Table = Account.EntityLogicalName,
            DisplayName = "Target",
            Description = "The row",
        };
        var property = new CustomApiResponsePropertyAttribute("Score", CustomApiParameterType.Integer)
        {
            Table = Account.EntityLogicalName,
            DisplayName = "Score",
            Description = "The score",
        };

        Assert.AreEqual("Target", parameter.Name);
        Assert.AreEqual(CustomApiParameterType.EntityReference, parameter.Type);
        Assert.IsTrue(parameter.IsOptional);
        Assert.AreEqual(Account.EntityLogicalName, parameter.Table);
        Assert.AreEqual("Target", parameter.DisplayName);
        Assert.AreEqual("The row", parameter.Description);
        Assert.IsFalse(new CustomApiRequestParameterAttribute("X", CustomApiParameterType.String).IsOptional);
        Assert.AreEqual("Score", property.Name);
        Assert.AreEqual(CustomApiParameterType.Integer, property.Type);
        Assert.AreEqual(Account.EntityLogicalName, property.Table);
        Assert.AreEqual("Score", property.DisplayName);
        Assert.AreEqual("The score", property.Description);
    }

    [TestMethod]
    public void EnumValues_AreThePlatformNumbers()
    {
        Assert.AreEqual(1, (int)PluginImageType.Post);
        Assert.AreEqual(2, (int)PluginImageType.Both);
        Assert.AreEqual(2, (int)CustomApiBindingType.EntityCollection);
        Assert.AreEqual(1, (int)CustomApiStepType.AsyncOnly);
        Assert.AreEqual(12, (int)CustomApiParameterType.Guid);
        Assert.AreEqual(2, (int)PluginRunAs.User);
    }

    [TestMethod]
    public void Usage_AllowsRepetitionOnClassesOnly_ExceptCustomApi()
    {
        static AttributeUsageAttribute Usage(Type type) =>
            type.GetCustomAttributes(typeof(AttributeUsageAttribute), false).Cast<AttributeUsageAttribute>().Single();

        foreach (var type in new[] { typeof(PluginStepAttribute), typeof(PluginImageAttribute), typeof(CustomApiRequestParameterAttribute), typeof(CustomApiResponsePropertyAttribute) })
        {
            Assert.IsTrue(Usage(type).AllowMultiple, type.Name);
            Assert.AreEqual(AttributeTargets.Class, Usage(type).ValidOn, type.Name);
            Assert.IsFalse(Usage(type).Inherited, type.Name);
        }

        Assert.IsFalse(Usage(typeof(CustomApiAttribute)).AllowMultiple);
    }
}
