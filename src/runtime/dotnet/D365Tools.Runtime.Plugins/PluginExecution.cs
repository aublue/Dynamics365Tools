// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Everything one plug-in execution works with: the context, the log, organization services for an explicit
/// identity, and the services registered in <see cref="PluginBase.ConfigureServices"/>. Created per execution and
/// never shared, so caching inside it keeps plug-ins stateless.
/// </summary>
public sealed class PluginExecution
{
    private readonly PluginServices _services;
    private readonly Dictionary<Type, object> _instances = new Dictionary<Type, object>();
    private readonly Dictionary<Guid, IOrganizationService> _userServices = new Dictionary<Guid, IOrganizationService>();
    private IOrganizationService? _systemService;

    /// <summary>Creates the execution.</summary>
    /// <param name="serviceProvider">The provider the platform passed to the plug-in.</param>
    /// <param name="services">The service registrations of this execution.</param>
    /// <exception cref="InvalidOperationException">The provider serves no plug-in execution context.</exception>
    public PluginExecution(IServiceProvider serviceProvider, PluginServices services)
    {
        ServiceProvider = Guard.NotNull(serviceProvider);
        _services = Guard.NotNull(services);
        Context = serviceProvider.GetService(typeof(IPluginExecutionContext)) as IPluginExecutionContext
            ?? throw new InvalidOperationException("The service provider serves no IPluginExecutionContext.");
    }

    /// <summary>Gets the provider the platform passed to the plug-in.</summary>
    public IServiceProvider ServiceProvider { get; }

    /// <summary>Gets the execution context.</summary>
    public IPluginExecutionContext Context { get; }

    /// <summary>Gets the structured log of this execution.</summary>
    public IPluginLog Log => Get<IPluginLog>();

    /// <summary>Returns the organization service that acts as the user the step runs as (<c>UserId</c>).</summary>
    /// <returns>The service; the same instance for every call of this execution.</returns>
    public IOrganizationService AsUser()
    {
        return ForUser(Context.UserId);
    }

    /// <summary>Returns the organization service that acts as the user who started the operation (<c>InitiatingUserId</c>).</summary>
    /// <returns>The service; the same instance for every call of this execution.</returns>
    public IOrganizationService AsInitiatingUser()
    {
        return ForUser(Context.InitiatingUserId);
    }

    /// <summary>Returns the organization service that acts as the system user.</summary>
    /// <returns>The service; the same instance for every call of this execution.</returns>
    public IOrganizationService AsSystem()
    {
        return _systemService ??= Factory().CreateOrganizationService(null);
    }

    /// <summary>
    /// Returns a service: a registered one (created on first use, then kept for this execution) or else one the
    /// platform's provider serves.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The service.</returns>
    /// <exception cref="InvalidOperationException">The service is neither registered nor served by the platform.</exception>
    public TService Get<TService>()
        where TService : class
    {
        var type = typeof(TService);
        if (!_instances.TryGetValue(type, out var instance))
        {
            instance = Create(type);
            _instances.Add(type, instance);
        }

        return (TService)instance;
    }

    private object Create(Type type)
    {
        if (_services.TryGetFactory(type, out var factory))
        {
            return factory!(this);
        }

        return ServiceProvider.GetService(type)
            ?? throw new InvalidOperationException("No service of type " + type.FullName + " is registered or served by the platform.");
    }

    private IOrganizationService ForUser(Guid userId)
    {
        if (!_userServices.TryGetValue(userId, out var service))
        {
            service = Factory().CreateOrganizationService(userId);
            _userServices.Add(userId, service);
        }

        return service;
    }

    private IOrganizationServiceFactory Factory()
    {
        return Get<IOrganizationServiceFactory>();
    }
}
