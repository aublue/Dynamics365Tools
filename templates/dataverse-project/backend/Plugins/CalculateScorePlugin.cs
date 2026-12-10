// SPDX-License-Identifier: MIT

using Acme.Model;
using Acme.Texts;
using D365Tools.Runtime.I18n;
using D365Tools.Runtime.Plugins;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Acme.Plugins;

/// <summary>
/// Reference custom API <c>acme_CalculateScore</c>: scores an account from its credit limit. The attributes are the
/// registration source (dvt plugin manifest writes registration.json from them); the early-bound request and
/// response classes provide the parameter names.
/// </summary>
[CustomApi(
    Acme_CalculateScoreRequest.MessageName,
    DisplayName = "Calculate score",
    Description = "Calculates the score of an account.")]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.Account, CustomApiParameterType.EntityReference, Table = Account.EntityLogicalName)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.Weight, CustomApiParameterType.Decimal, Description = "Weight of the credit limit, above 0 and at most 10.")]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.IncludeCreditLimit, CustomApiParameterType.Boolean, IsOptional = true)]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Score, CustomApiParameterType.Decimal)]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Rating, CustomApiParameterType.String)]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Summary, CustomApiParameterType.String)]
public sealed class CalculateScorePlugin : ProjectPluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        var context = execution.Context;
        context.Expect()
            .Message(Acme_CalculateScoreRequest.MessageName)
            .Stage(PluginStage.MainOperation)
            .Validate();

        var reference = context.GetInput<EntityReference>(Acme_CalculateScoreRequest.ParameterNames.Account);
        var weight = context.GetInput<decimal>(Acme_CalculateScoreRequest.ParameterNames.Weight);
        var includeCreditLimit = !context.TryGetInput<bool>(Acme_CalculateScoreRequest.ParameterNames.IncludeCreditLimit, out var include) || include;
        ScoreRules.EnsureWeight(weight);

        var account = execution.AsUser()
            .Retrieve(reference.LogicalName, reference.Id, new ColumnSet(Account.Fields.Name, Account.Fields.CreditLimit))
            .ToEntity<Account>();
        var score = ScoreRules.Score(includeCreditLimit ? account.CreditLimit?.Value : null, weight);

        var translator = new Translator(execution.Get<ITranslationCatalog>(), execution.Get<ILanguageProvider>());
        var rating = translator.Translate(ScoreRules.Rating(score), TranslationArguments.Empty);
        var summary = translator.Translate(
            TextKeys.Score.Summary,
            TranslationArguments.Create(
                new TranslationArgument("name", account.Name ?? string.Empty),
                new TranslationArgument("score", score),
                new TranslationArgument("rating", rating)));

        context.SetOutput(Acme_CalculateScoreResponse.ResultNames.Score, score);
        context.SetOutput(Acme_CalculateScoreResponse.ResultNames.Rating, rating);
        context.SetOutput(Acme_CalculateScoreResponse.ResultNames.Summary, summary);
    }
}
