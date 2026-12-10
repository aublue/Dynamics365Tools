// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>Runs a plug-in class the way the platform does: construct with configuration, call <c>Execute</c>.</summary>
public static class PluginRunner
{
    /// <summary>Runs the plug-in against a context. Exceptions from the plug-in are captured in the result.</summary>
    /// <typeparam name="TPlugin">The plug-in class.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="organizationService">The service the factory returns, or null when the plug-in needs none.</param>
    /// <param name="unsecureConfiguration">The unsecure configuration string, or null.</param>
    /// <param name="secureConfiguration">The secure configuration string, or null.</param>
    /// <returns>The outcome of the run.</returns>
    public static PluginRunResult Execute<TPlugin>(
        IPluginExecutionContext7 context,
        IOrganizationService? organizationService = null,
        string? unsecureConfiguration = null,
        string? secureConfiguration = null)
        where TPlugin : IPlugin
    {
        var provider = new FakeServiceProvider(context, organizationService);
        return Execute<TPlugin>(provider, unsecureConfiguration, secureConfiguration);
    }

    /// <summary>Runs the plug-in with a prepared provider. Exceptions from the plug-in are captured in the result.</summary>
    /// <typeparam name="TPlugin">The plug-in class.</typeparam>
    /// <param name="provider">The provider to pass to the plug-in.</param>
    /// <param name="unsecureConfiguration">The unsecure configuration string, or null.</param>
    /// <param name="secureConfiguration">The secure configuration string, or null.</param>
    /// <returns>The outcome of the run.</returns>
    public static PluginRunResult Execute<TPlugin>(
        FakeServiceProvider provider,
        string? unsecureConfiguration = null,
        string? secureConfiguration = null)
        where TPlugin : IPlugin
    {
        Guard.NotNull(provider);
        var plugin = Create<TPlugin>(unsecureConfiguration, secureConfiguration);
        try
        {
            plugin.Execute(provider);
            return new PluginRunResult(provider, null);
        }
        catch (Exception exception)
        {
            return new PluginRunResult(provider, exception);
        }
    }

    private static TPlugin Create<TPlugin>(string? unsecure, string? secure)
        where TPlugin : IPlugin
    {
        var type = typeof(TPlugin);
        var both = type.GetConstructor(new[] { typeof(string), typeof(string) });
        if (both is not null)
        {
            return (TPlugin)both.Invoke(new object?[] { unsecure, secure });
        }

        var single = type.GetConstructor(new[] { typeof(string) });
        if (single is not null)
        {
            return (TPlugin)single.Invoke(new object?[] { unsecure });
        }

        return Activator.CreateInstance<TPlugin>();
    }
}
