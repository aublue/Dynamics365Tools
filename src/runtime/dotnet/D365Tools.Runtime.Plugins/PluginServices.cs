// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// The service registrations of one plug-in execution: a minimal composition root without a container. Each
/// registration is a factory that receives the execution; <see cref="PluginExecution.Get{TService}"/> calls it at
/// most once per execution and keeps the instance until the execution ends. Nothing outlives the execution.
/// </summary>
public sealed class PluginServices
{
    private readonly Dictionary<Type, Func<PluginExecution, object>> _factories =
        new Dictionary<Type, Func<PluginExecution, object>>();

    /// <summary>Registers or replaces the factory of a service.</summary>
    /// <typeparam name="TService">The type that is asked for, usually an interface.</typeparam>
    /// <param name="factory">Creates the service for the execution.</param>
    /// <returns>This registry.</returns>
    public PluginServices Add<TService>(Func<PluginExecution, TService> factory)
        where TService : class
    {
        Guard.NotNull(factory);
        _factories[typeof(TService)] = execution => factory(execution);
        return this;
    }

    /// <summary>Returns whether a factory is registered for the type.</summary>
    /// <typeparam name="TService">The type.</typeparam>
    /// <returns>True when registered.</returns>
    public bool Contains<TService>()
        where TService : class
    {
        return _factories.ContainsKey(typeof(TService));
    }

    internal bool TryGetFactory(Type serviceType, out Func<PluginExecution, object>? factory)
    {
        return _factories.TryGetValue(serviceType, out factory);
    }
}
