// SPDX-License-Identifier: MIT

using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>Entry point of the fluent execution-context checks.</summary>
public static class ContextExpectationExtensions
{
    /// <summary>Starts describing the context the plug-in expects. Finish with <see cref="ContextExpectation.Validate"/> or <see cref="ContextExpectation.ShouldRun"/>.</summary>
    /// <param name="context">The execution context.</param>
    /// <returns>The expectation.</returns>
    public static ContextExpectation Expect(this IPluginExecutionContext context)
    {
        return new ContextExpectation(Guard.NotNull(context));
    }
}
