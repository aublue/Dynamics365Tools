// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>What happened when a plug-in ran.</summary>
public sealed class PluginRunResult
{
    private const string TargetKey = "Target";

    /// <summary>Creates a result.</summary>
    /// <param name="provider">The provider the plug-in ran with.</param>
    /// <param name="exception">The exception the plug-in threw, or null.</param>
    public PluginRunResult(FakeServiceProvider provider, Exception? exception)
    {
        Provider = provider;
        Exception = exception;
    }

    /// <summary>Gets the provider the plug-in ran with, including all recorders.</summary>
    public FakeServiceProvider Provider { get; }

    /// <summary>Gets the exception the plug-in threw, or null when it completed.</summary>
    public Exception? Exception { get; }

    /// <summary>Gets a value indicating whether the plug-in completed without an exception.</summary>
    public bool Succeeded => Exception is null;

    /// <summary>Gets the trace lines the plug-in wrote.</summary>
    public IReadOnlyList<string> Traces => Provider.Tracing.Lines;

    /// <summary>Gets the output parameters after the run.</summary>
    public ParameterCollection OutputParameters => Provider.Context.OutputParameters;

    /// <summary>Gets the target row after the run, including changes the plug-in made, or null when the target is not a row.</summary>
    public Entity? Target => Provider.Context.InputParameters.TryGetValue(TargetKey, out var value) ? value as Entity : null;

    /// <summary>Throws when the plug-in threw, keeping its exception as the cause.</summary>
    /// <exception cref="InvalidOperationException">The plug-in threw.</exception>
    public void ThrowIfFailed()
    {
        if (Exception is not null)
        {
            throw new InvalidOperationException("The plug-in threw an exception: " + Exception.Message, Exception);
        }
    }
}
