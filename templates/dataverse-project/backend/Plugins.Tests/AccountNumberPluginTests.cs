// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Runtime.Plugins;
using D365Tools.Testing;
using TestStage = D365Tools.Testing.PluginStage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace Acme.Plugins.Tests;

[TestClass]
public sealed class AccountNumberPluginTests
{
    private static readonly Guid AccountId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    [TestMethod]
    public void Create_NormalisesTheNumber()
    {
        var target = new Account { AccountNumber = "  ab-12 " };

        var result = PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Create, target).Build(), Support.ServiceWithLanguage(null));

        result.ThrowIfFailed();
        Assert.AreEqual("AB-12", target.AccountNumber);
    }

    [TestMethod]
    public void Create_BlankNumber_IsCleared()
    {
        var target = new Account { AccountNumber = "   " };

        PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Create, target).Build(), Support.ServiceWithLanguage(null)).ThrowIfFailed();

        Assert.IsNull(target.AccountNumber);
    }

    [TestMethod]
    public void Create_WithoutNumber_ChangesNothing()
    {
        var target = new Account { Name = "Contoso" };

        PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Create, target).Build(), Support.ServiceWithLanguage(null)).ThrowIfFailed();

        Assert.IsFalse(target.Contains(Account.Fields.AccountNumber));
    }

    [TestMethod]
    public void Create_TooLongNumber_FailsInEnglishByDefault()
    {
        var target = new Account { Name = "Contoso", AccountNumber = new string('x', AccountNumberPlugin.MaximumLength + 1) };

        var result = PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Create, target).Build(), Support.ServiceWithLanguage(null));

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        StringAssert.Contains(result.Exception.Message, "The account number of Contoso must not be longer than 20 characters.", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Create_TooLongNumber_FailsInGermanForAGermanUser()
    {
        var target = new Account { Name = "Contoso", AccountNumber = new string('x', AccountNumberPlugin.MaximumLength + 1) };

        var result = PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Create, target).Build(), Support.ServiceWithLanguage(Support.German));

        StringAssert.Contains(result.Exception!.Message, "Die Firmennummer von Contoso darf höchstens 20 Zeichen lang sein.", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Update_ChangingASetNumber_IsRejected()
    {
        var target = new Account { Id = AccountId, AccountNumber = "NEW-1" };
        var context = Support.Account(PluginMessage.Update, target)
            .PreImage(PluginImages.PreImage, new Account { Id = AccountId, Name = "Contoso", AccountNumber = "OLD-1" })
            .Build();

        var result = PluginRunner.Execute<AccountNumberPlugin>(context, Support.ServiceWithLanguage(Support.German));

        StringAssert.Contains(result.Exception!.Message, "Die Firmennummer von Contoso kann nach der Vergabe nicht mehr geändert werden.", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Update_SameNumberInOtherCase_IsAccepted()
    {
        var target = new Account { Id = AccountId, AccountNumber = "old-1" };
        var context = Support.Account(PluginMessage.Update, target)
            .PreImage(PluginImages.PreImage, new Account { Id = AccountId, AccountNumber = "OLD-1" })
            .Build();

        PluginRunner.Execute<AccountNumberPlugin>(context, Support.ServiceWithLanguage(null)).ThrowIfFailed();

        Assert.AreEqual("OLD-1", target.AccountNumber);
    }

    [TestMethod]
    public void Update_FirstNumber_IsAccepted()
    {
        var target = new Account { Id = AccountId, AccountNumber = "new-1" };
        var context = Support.Account(PluginMessage.Update, target)
            .PreImage(PluginImages.PreImage, new Account { Id = AccountId, Name = "Contoso" })
            .Build();

        PluginRunner.Execute<AccountNumberPlugin>(context, Support.ServiceWithLanguage(null)).ThrowIfFailed();

        Assert.AreEqual("NEW-1", target.AccountNumber);
    }

    [TestMethod]
    public void Update_WithoutNumberInTheTarget_ChangesNothing()
    {
        var target = new Account { Id = AccountId, Name = "Renamed" };
        var context = Support.Account(PluginMessage.Update, target)
            .PreImage(PluginImages.PreImage, new Account { Id = AccountId, AccountNumber = "OLD-1" })
            .Build();

        PluginRunner.Execute<AccountNumberPlugin>(context, Support.ServiceWithLanguage(null)).ThrowIfFailed();

        Assert.IsFalse(target.Contains(Account.Fields.AccountNumber));
    }

    [TestMethod]
    public void Update_WithoutThePreImageOfTheStep_IsRejectedAsWrongRegistration()
    {
        var target = new Account { Id = AccountId, AccountNumber = "NEW-1" };

        var result = PluginRunner.Execute<AccountNumberPlugin>(Support.Account(PluginMessage.Update, target).Build(), Support.ServiceWithLanguage(null));

        StringAssert.Contains(result.Exception!.Message, "(plugin.expect.preImage)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void WrongStage_IsRejected()
    {
        var context = Support.Account(PluginMessage.Create, new Account { AccountNumber = "A" }).Stage(TestStage.PostOperation).Build();

        var result = PluginRunner.Execute<AccountNumberPlugin>(context, Support.ServiceWithLanguage(null));

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Exception!.Message, "(plugin.expect.step)", StringComparison.Ordinal);
    }
}
