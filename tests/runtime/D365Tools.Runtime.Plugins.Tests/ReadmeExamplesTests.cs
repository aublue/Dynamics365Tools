// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;
using TestStage = D365Tools.Testing.PluginStage;

namespace D365Tools.Runtime.Plugins.Tests;

/// <summary>The plug-in examples of the repository README, verbatim, run against the testing library.</summary>
[TestClass]
public sealed class ReadmeExamplesTests
{
    [TestMethod]
    public void AccountPlugin_MatchingRegistration_Runs()
    {
        var context = Contexts.AccountUpdate().Build();

        var result = PluginRunner.Execute<AccountPlugin>(context, Substitute.For<IOrganizationService>());

        result.ThrowIfFailed();
        Assert.IsTrue(context.SharedVariables.ContainsKey("D365Tools.Running." + context.OwningExtension.Id));
    }

    [TestMethod]
    public void AccountPlugin_WrongStage_FailsWithTranslatedKeyedError()
    {
        var user = Guid.NewGuid();
        var service = Substitute.For<IOrganizationService>();
        var settings = new Entity("usersettings", user);
        settings.Attributes["uilanguageid"] = 1031;
        service.Retrieve("usersettings", user, Arg.Any<Microsoft.Xrm.Sdk.Query.ColumnSet>()).Returns(settings);
        var context = Contexts.AccountUpdate().Stage(TestStage.PostOperation).InitiatingUserId(user).Build();

        var result = PluginRunner.Execute<AccountPlugin>(context, service);

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual(
            "Das Plug-in erwartet die Phase PreOperation, läuft aber in PostOperation. (plugin.expect.stage)",
            result.Exception.Message);
    }

    [TestMethod]
    public void ConditionExample_NameChanged_UpdatesAsUser()
    {
        var user = Guid.NewGuid();
        var service = Substitute.For<IOrganizationService>();
        var target = new Account { Id = Guid.NewGuid(), Name = "New name" };
        var context = Contexts.AccountUpdate(target).UserId(user).Build();

        var result = PluginRunner.Execute<ConditionPlugin>(context, service);

        result.ThrowIfFailed();
        result.Provider.Factory.AssertRequestedForUser(user);
        service.Received(1).Update(Arg.Is<Entity>(e =>
            e.Id == target.Id && ((Account)e).Description == "New name" && !e.Contains(Account.Fields.Name)));
    }

    [TestMethod]
    public void ConditionExample_NameUnchanged_EndsSilently()
    {
        var service = Substitute.For<IOrganizationService>();
        var context = Contexts.AccountUpdate(new Account { Id = Guid.NewGuid(), AccountNumber = "2" }).Build();

        var result = PluginRunner.Execute<ConditionPlugin>(context, service);

        result.ThrowIfFailed();
        Assert.AreEqual(0, result.Provider.Factory.Requests.Count);
        service.DidNotReceiveWithAnyArgs().Update(default!);
    }

    public sealed class AccountPlugin : PluginBase
    {
        protected override void Execute(PluginExecution execution)
        {
            var context = execution.Context;
            context.Expect()
                .Message(PluginMessage.Update)
                .Stage(PluginStage.PreOperation)
                .Mode(PluginMode.Synchronous)
                .Entity<Account>()
                .NotReentrant()
                .HasPreImage(AccountImages.PreImage)
                .Validate();

            Account target = context.GetTarget<Account>();
            Account pre    = context.GetPreImage<Account>();
            Assert.AreEqual("New name", target.Name);
            Assert.AreEqual("Old name", pre.Name);
        }
    }

    public sealed class ConditionPlugin : PluginBase
    {
        protected override void Execute(PluginExecution execution)
        {
            var context = execution.Context;
            if (!context.Expect().Entity<Account>().ChangedAny(Account.Fields.Name).ShouldRun())
            {
                return;
            }

            Account merged = context.GetMerged<Account>();       // pre-image overlaid with the target, no round trip
            execution.AsUser().Update(new Account { Id = merged.Id, Description = merged.Name });
        }
    }
}
