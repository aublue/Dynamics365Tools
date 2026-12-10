// SPDX-License-Identifier: MIT

using %%ModelNamespace%%;
using D365Tools.Runtime.Plugins;

namespace %%Namespace%%;

/// <summary>
/// %%Summary%%
/// </summary>
/// <remarks>
/// The attribute is the registration source: <c>dvt plugin manifest</c> writes registration.json from it, and the
/// registration check generated into this partial class rejects any other message, table, stage or mode before
/// <see cref="Execute(PluginExecution)"/> runs.
/// </remarks>
[PluginStep(
    PluginMessage.%%Message%%,
    %%Table%%.EntityLogicalName,
    PluginStage.%%Stage%%%%ModeArgument%%,
    Name = "%%StepName%%")]
public sealed partial class %%Class%% : ProjectPluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        // Business conditions go first, for example: if (!execution.Context.Expect().ChangedAny(...).ShouldRun()) return;
        // Read the row with execution.Context.%%TargetAccess%%, report problems with
        // throw new D365Exception(TextKeys...) and keep business rules in plain static classes.
    }
}
