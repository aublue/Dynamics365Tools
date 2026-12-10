// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Testing;

/// <summary>
/// The service provider a plug-in receives in <c>Execute</c>. It serves the execution context (under every
/// context interface version), tracing, the organization service factory, the notification service and the
/// telemetry logger. Other services can be added with <see cref="Add{TService}"/>.
/// </summary>
public sealed class FakeServiceProvider : IServiceProvider
{
    private readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();

    /// <summary>Creates a provider around a context. Tracing, notifications and logging are fresh recorders.</summary>
    /// <param name="context">The execution context to serve.</param>
    /// <param name="organizationService">
    /// The service every factory request returns. Without one, a factory request throws.
    /// </param>
    public FakeServiceProvider(IPluginExecutionContext7 context, IOrganizationService? organizationService = null)
    {
        Context = Guard.NotNull(context);
        Factory = organizationService is null
            ? new RecordingOrganizationServiceFactory(NoService)
            : new RecordingOrganizationServiceFactory(organizationService);
        Register(typeof(IPluginExecutionContext), context);
        Register(typeof(IPluginExecutionContext2), context);
        Register(typeof(IPluginExecutionContext3), context);
        Register(typeof(IPluginExecutionContext4), context);
        Register(typeof(IPluginExecutionContext5), context);
        Register(typeof(IPluginExecutionContext6), context);
        Register(typeof(IPluginExecutionContext7), context);
        Register(typeof(IExecutionContext), context);
        Register(typeof(ITracingService), Tracing);
        Register(typeof(IOrganizationServiceFactory), Factory);
        Register(typeof(IServiceEndpointNotificationService), Notifications);
        Register(typeof(ILogger), Logger);
    }

    /// <summary>Gets the served execution context.</summary>
    public IPluginExecutionContext7 Context { get; }

    /// <summary>Gets the tracing service the plug-in writes to.</summary>
    public RecordingTracingService Tracing { get; } = new RecordingTracingService();

    /// <summary>Gets the factory that records which users the plug-in asked for.</summary>
    public RecordingOrganizationServiceFactory Factory { get; }

    /// <summary>Gets the recorder for posts to service endpoints.</summary>
    public RecordingNotificationService Notifications { get; } = new RecordingNotificationService();

    /// <summary>Gets the recorder for plug-in telemetry.</summary>
    public RecordingLogger Logger { get; } = new RecordingLogger();

    /// <summary>Serves a replacement or additional service under the given type.</summary>
    /// <typeparam name="TService">The type the plug-in asks for.</typeparam>
    /// <param name="service">The instance to return.</param>
    /// <returns>This provider.</returns>
    public FakeServiceProvider Add<TService>(TService service)
        where TService : class
    {
        Register(typeof(TService), Guard.NotNull(service));
        return this;
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType)
    {
        return _services.TryGetValue(Guard.NotNull(serviceType), out var service) ? service : null;
    }

    private static IOrganizationService NoService(Guid? userId)
    {
        throw new InvalidOperationException(
            "No organization service was supplied. Pass one to the FakeServiceProvider constructor.");
    }

    private void Register(Type type, object service)
    {
        _services[type] = service;
    }
}
