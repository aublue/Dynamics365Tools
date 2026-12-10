// SPDX-License-Identifier: MIT

using %%ModelNamespace%%;
using D365Tools.Runtime.Plugins;

namespace %%Namespace%%;

/// <summary>
/// %%Summary%%
/// </summary>
/// <remarks>
/// The attribute is the registration source: <c>dvt plugin manifest</c> writes registration.json from it.
/// </remarks>
[PluginStep(
    PluginMessage.%%Message%%,
    %%Table%%.EntityLogicalName,
    PluginStage.%%Stage%%%%ModeArgument%%,
    Name = "%%StepName%%")]
public sealed class %%Class%% : ProjectPluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        var context = execution.Context;
        context.Expect()
            .Message(PluginMessage.%%Message%%)
            .Stage(PluginStage.%%Stage%%)%%ModeExpect%%
            .Entity<%%Table%%>()
            .HasTarget()
            .Validate();

        // Read the row with context.%%TargetAccess%%, report problems with
        // throw new D365Exception(TextKeys...) and keep business rules in plain static classes.
    }
}
