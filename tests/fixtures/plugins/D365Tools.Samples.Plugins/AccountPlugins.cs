// SPDX-License-Identifier: AGPL-3.0-only

using Acme.Model;
using D365Tools.Runtime.Plugins;

namespace D365Tools.Samples.Plugins;

/// <summary>Keeps the account number in sync: a filtered update step with a pre-image.</summary>
[PluginStep(
    PluginMessage.Update,
    Account.EntityLogicalName,
    PluginStage.PreOperation,
    FilteringAttributes = new[] { Account.Fields.Name, Account.Fields.AccountNumber },
    Description = "Checks the account number when the name changes.")]
[PluginImage(PluginImages.PreImage, PluginImageType.Pre, Account.Fields.Name, Account.Fields.AccountNumber)]
public sealed class AccountNumberPlugin : PluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        execution.Context.Expect()
            .Message(PluginMessage.Update)
            .Stage(PluginStage.PreOperation)
            .Entity<Account>()
            .HasPreImage(PluginImages.PreImage)
            .Validate();
    }
}

/// <summary>Follows up on new and deleted accounts in the background, as an integration user.</summary>
[PluginStep(
    PluginMessage.Create,
    Account.EntityLogicalName,
    PluginStage.PostOperation,
    PluginMode.Asynchronous,
    Name = "Account follow-up: create",
    ExecutionOrder = 10,
    AsyncAutoDelete = true,
    RunAs = PluginRunAs.User,
    RunAsUserKey = "integration",
    ConfigurationKey = "account-follow-up")]
[PluginStep(PluginMessage.Delete, Account.EntityLogicalName, PluginStage.PreOperation, Name = "Account follow-up: delete", RunAs = PluginRunAs.System)]
[PluginImage(PluginImages.PostImage, PluginImageType.Post, Account.Fields.Name, Step = "Account follow-up: create")]
[PluginImage(PluginImages.PreImage, PluginImageType.Pre, Account.Fields.Name, Account.Fields.OwnerId, Step = "Account follow-up: delete")]
public sealed class AccountFollowUpPlugin : PluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        execution.Context.Expect()
            .Message(PluginMessage.Create, PluginMessage.Delete)
            .Entity<Account>()
            .Validate();
    }
}

/// <summary>A message-only step: associations of any table.</summary>
[PluginStep(PluginMessage.Associate, PluginStage.PostOperation)]
public sealed class AssociationPlugin : PluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        execution.Context.Expect().Message(PluginMessage.Associate).Validate();
    }
}
