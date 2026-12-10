// SPDX-License-Identifier: MIT

using %%ModelNamespace%%;
using D365Tools.Runtime.Plugins;

namespace %%Namespace%%;

/// <summary>
/// Custom API <c>%%UniqueName%%</c>. The attributes are the registration source (dvt plugin manifest writes
/// registration.json from them); the early-bound request and response classes provide the parameter names. The
/// registration check generated into this partial class makes sure the class runs as the main operation of the API.
/// </summary>
[CustomApi(
    %%Request%%.MessageName%%ApiOptions%%)]
%%Parameters%%%%Properties%%public sealed partial class %%Class%% : ProjectPluginBase
{
    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        // Read the inputs with execution.Context.GetInput<T>(%%Request%%.ParameterNames.<Name>),
        // write the outputs with execution.Context.SetOutput(%%Response%%.ResultNames.<Name>, value)
        // and keep business rules in plain static classes.
    }
}
