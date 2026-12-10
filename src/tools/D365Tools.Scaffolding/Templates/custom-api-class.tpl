// SPDX-License-Identifier: MIT

using %%ModelNamespace%%;
using D365Tools.Runtime.Plugins;

namespace %%Namespace%%;

/// <summary>
/// Custom API <c>%%UniqueName%%</c>. The attributes are the registration source (dvt plugin manifest writes
/// registration.json from them); the early-bound request and response classes provide the parameter names.
/// </summary>
[CustomApi(
    %%Request%%.MessageName%%ApiOptions%%)]
%%Parameters%%%%Properties%%public sealed class %%Class%% : ProjectPluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        var context = execution.Context;
        context.Expect()
            .Message(%%Request%%.MessageName)
            .Stage(PluginStage.MainOperation)
            .Validate();

        // Read the inputs with context.GetInput<T>(%%Request%%.ParameterNames.<Name>) and write the outputs with
        // context.SetOutput(%%Response%%.ResultNames.<Name>, value). Keep business rules in plain static classes.
    }
}
