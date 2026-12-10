// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Testing;
using D365Tools.Testing.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace Acme.Plugins.Tests;

[TestClass]
public sealed class CalculateScorePluginTests
{
    private static readonly Guid AccountId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private static InMemoryOrganizationService ServiceWithAccount(int? languageId, decimal? creditLimit)
    {
        var service = Support.ServiceWithLanguage(languageId);
        var account = new Account { Id = AccountId, Name = "Contoso" };
        if (creditLimit is not null)
        {
            account.CreditLimit = new Money(creditLimit.Value);
        }

        service.Seed(account);
        return service;
    }

    private static EntityReference Reference => new EntityReference(Account.EntityLogicalName, AccountId);

    [TestMethod]
    public void Scores_FromTheCreditLimit_InEnglish()
    {
        var context = Support.ScoreRequest(Reference, 2m).Build();

        var result = PluginRunner.Execute<CalculateScorePlugin>(context, ServiceWithAccount(null, 30000m));

        result.ThrowIfFailed();
        Assert.AreEqual(60m, result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Score]);
        Assert.AreEqual("medium", result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Rating]);
        Assert.AreEqual("Contoso scores 60 (medium).", result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Summary]);
    }

    [TestMethod]
    public void Scores_AreTranslatedForAGermanUser()
    {
        var context = Support.ScoreRequest(Reference, 10m).Build();

        var result = PluginRunner.Execute<CalculateScorePlugin>(context, ServiceWithAccount(Support.German, 50000m));

        result.ThrowIfFailed();
        Assert.AreEqual(100m, result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Score]);
        Assert.AreEqual("hoch", result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Rating]);
        Assert.AreEqual("Contoso erreicht 100 Punkte (hoch).", result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Summary]);
    }

    [TestMethod]
    public void Scores_WithoutTheCreditLimit_AreLow()
    {
        var context = Support.ScoreRequest(Reference, 2m)
            .InputParameter(Acme_CalculateScoreRequest.ParameterNames.IncludeCreditLimit, false)
            .Build();

        var result = PluginRunner.Execute<CalculateScorePlugin>(context, ServiceWithAccount(null, 30000m));

        result.ThrowIfFailed();
        Assert.AreEqual(0m, result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Score]);
        Assert.AreEqual("low", result.OutputParameters[Acme_CalculateScoreResponse.ResultNames.Rating]);
    }

    [TestMethod]
    public void InvalidWeight_FailsWithATranslatedError()
    {
        var context = Support.ScoreRequest(Reference, 0m).Build();

        var result = PluginRunner.Execute<CalculateScorePlugin>(context, ServiceWithAccount(Support.German, 1m));

        StringAssert.Contains(result.Exception!.Message, "Das Gewicht muss größer als 0 und höchstens 10 sein, ist aber 0.", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MissingInput_Fails()
    {
        var result = PluginRunner.Execute<CalculateScorePlugin>(Support.ScoreRequest(Reference, null).Build(), ServiceWithAccount(null, 1m));

        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public void UnknownAccount_Fails()
    {
        var result = PluginRunner.Execute<CalculateScorePlugin>(Support.ScoreRequest(Reference, 1m).Build(), Support.ServiceWithLanguage(null));

        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public void WrongMessage_IsRejected()
    {
        var context = Support.ScoreRequest(Reference, 1m).Message("acme_Other").Build();

        Assert.IsFalse(PluginRunner.Execute<CalculateScorePlugin>(context, ServiceWithAccount(null, 1m)).Succeeded);
    }
}
