// SPDX-License-Identifier: AGPL-3.0-only

using Acme.Model;
using D365Tools.Runtime.Plugins;

namespace D365Tools.Samples.Plugins;

/// <summary>The main-operation plug-in of the custom API <c>acme_CalculateScore</c>, bound to a project.</summary>
[CustomApi(
    Acme_CalculateScoreRequest.MessageName,
    DisplayName = "Calculate score",
    Description = "Calculates the score of a project.",
    BindingType = CustomApiBindingType.Entity,
    BoundTable = Acme_Project.EntityLogicalName,
    AllowedStepType = CustomApiStepType.AsyncOnly)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.Target, CustomApiParameterType.EntityReference, Table = Acme_Project.EntityLogicalName)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.Account, CustomApiParameterType.EntityReference, IsOptional = true, Table = Account.EntityLogicalName)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.AsOf, CustomApiParameterType.DateTime, IsOptional = true)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.IncludeBudget, CustomApiParameterType.Boolean, IsOptional = true)]
[CustomApiRequestParameter(Acme_CalculateScoreRequest.ParameterNames.Weight, CustomApiParameterType.Decimal, Description = "Weight of the budget.")]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Rating, CustomApiParameterType.Picklist)]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Score, CustomApiParameterType.Decimal, DisplayName = "Score")]
[CustomApiResponseProperty(Acme_CalculateScoreResponse.ResultNames.Summary, CustomApiParameterType.String)]
public sealed class CalculateScorePlugin : PluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        execution.Context.Expect()
            .Message(Acme_CalculateScoreRequest.MessageName)
            .Stage(PluginStage.MainOperation)
            .Validate();
    }
}
