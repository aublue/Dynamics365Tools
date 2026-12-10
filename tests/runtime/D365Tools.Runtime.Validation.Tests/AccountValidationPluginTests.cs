// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Runtime.Plugins;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;
using TestStage = D365Tools.Testing.PluginStage;

namespace D365Tools.Runtime.Validation.Tests;

/// <summary>
/// The reference plug-in of the unified validation: it runs the account rules of the project template (the committed
/// bundle built from <c>templates/dataverse-project/frontend/validation/account.rules.ts</c>) on create and update.
/// </summary>
[TestClass]
public sealed class AccountValidationPluginTests
{
    [TestMethod]
    public void Create_ValidAccount_Passes()
    {
        var context = Create(new Account { Name = "Contoso", AccountNumber = "DE-1234" });

        var result = PluginRunner.Execute<AccountValidationPlugin>(context, Substitute.For<IOrganizationService>());

        result.ThrowIfFailed();
    }

    [TestMethod]
    public void Create_MissingName_FailsWithTranslatedKeyedError()
    {
        var user = Guid.NewGuid();
        var context = Create(new Account { AccountNumber = "DE-1234" }, user);

        var result = PluginRunner.Execute<AccountValidationPlugin>(context, German(user));

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual("Geben Sie einen Wert ein. (validation.required)", result.Exception.Message);
    }

    [TestMethod]
    public void Update_ChecksTheMergedRecord()
    {
        var id = Guid.NewGuid();
        var context = Update(
            new Account { Id = id, Revenue = new Money(2_000_000m) },
            new Account { Id = id, Name = "Contoso" });

        var result = PluginRunner.Execute<AccountValidationPlugin>(context, Substitute.For<IOrganizationService>());

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual("Enter a value. (validation.required)", result.Exception.Message);
        Assert.IsTrue(result.Traces.Count > 0);
    }

    [TestMethod]
    public void Update_ValuesFromThePreImageCount()
    {
        var id = Guid.NewGuid();
        var context = Update(
            new Account { Id = id, Revenue = new Money(2_000_000m) },
            new Account { Id = id, Name = "Contoso", NumberOfEmployees = 12 });

        var result = PluginRunner.Execute<AccountValidationPlugin>(context, Substitute.For<IOrganizationService>());

        result.ThrowIfFailed();
    }

    private static FakePluginExecutionContext Create(Account target, Guid? user = null)
    {
        return new PluginContextBuilder()
            .Message(PluginMessage.Create)
            .Stage(TestStage.PreOperation)
            .Mode(ExecutionMode.Synchronous)
            .Target(target)
            .InitiatingUserId(user ?? Guid.NewGuid())
            .Build();
    }

    private static FakePluginExecutionContext Update(Account target, Account preImage)
    {
        return new PluginContextBuilder()
            .Message(PluginMessage.Update)
            .Stage(TestStage.PreOperation)
            .Mode(ExecutionMode.Synchronous)
            .Target(target)
            .PreImage(PluginImages.PreImage, preImage)
            .Build();
    }

    private static IOrganizationService German(Guid user)
    {
        var service = Substitute.For<IOrganizationService>();
        var settings = new Entity("usersettings", user);
        settings.Attributes["uilanguageid"] = 1031;
        service.Retrieve("usersettings", user, Arg.Any<Microsoft.Xrm.Sdk.Query.ColumnSet>()).Returns(settings);
        return service;
    }

    /// <summary>Validates accounts on create and update with the unified rules.</summary>
    public sealed class AccountValidationPlugin : PluginBase
    {
        // Parsed once per process on first use. Immutable and thread-safe: the only state shared between executions.
        private static readonly ValidationScript Rules =
            ValidationScript.FromEmbeddedResource(typeof(AccountValidationPlugin).Assembly, Bundles.Account);

        protected override void ConfigureServices(PluginServices services)
        {
            services.Add(_ => ValidationTextCatalog.Instance);
            services.Add(_ => new RecordValidator(Rules));
        }

        protected override void Execute(PluginExecution execution)
        {
            var context = execution.Context;
            context.Expect()
                .Message(PluginMessage.Create, PluginMessage.Update)
                .Stage(Plugins.PluginStage.PreValidation, Plugins.PluginStage.PreOperation)
                .Mode(PluginMode.Synchronous)
                .Entity<Account>()
                .HasTarget()
                .Validate();

            var account = context.TryGetPreImage<Account>(out _) ? context.GetMerged<Account>() : context.GetTarget<Account>();
            execution.Get<RecordValidator>().ThrowIfInvalid(account);
        }
    }
}
