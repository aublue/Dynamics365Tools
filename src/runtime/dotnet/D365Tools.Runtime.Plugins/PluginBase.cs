// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Base class of plug-ins. Each call of <see cref="Execute(IServiceProvider)"/> builds a fresh composition root
/// (<see cref="PluginServices"/> and <see cref="PluginExecution"/>), runs <see cref="Execute(PluginExecution)"/> and
/// turns every exception into an <see cref="InvalidPluginExecutionException"/> through
/// <see cref="PluginErrorMapper"/>. The class keeps no state between executions except the step configuration.
/// </summary>
/// <remarks>
/// Default services, each replaceable in <see cref="ConfigureServices"/>: <see cref="IPluginLog"/> (tracing plus
/// telemetry), <see cref="ITranslationCatalog"/> (the runtime texts; register the project's generated catalog, the
/// runtime texts stay available behind it) and <see cref="ILanguageProvider"/> (user interface language of the
/// initiating user, read lazily with the system service).
/// </remarks>
public abstract class PluginBase : IPlugin
{
    /// <summary>Creates the plug-in without step configuration.</summary>
    protected PluginBase()
        : this(null, null)
    {
    }

    /// <summary>Creates the plug-in with the step configuration the platform passes.</summary>
    /// <param name="unsecureConfiguration">The unsecure configuration, or null.</param>
    /// <param name="secureConfiguration">The secure configuration, or null.</param>
    protected PluginBase(string? unsecureConfiguration, string? secureConfiguration)
    {
        UnsecureConfiguration = unsecureConfiguration;
        SecureConfiguration = secureConfiguration;
    }

    /// <summary>Gets the unsecure configuration of the step, or null.</summary>
    protected string? UnsecureConfiguration { get; }

    /// <summary>Gets the secure configuration of the step, or null.</summary>
    protected string? SecureConfiguration { get; }

    /// <inheritdoc />
    public void Execute(IServiceProvider serviceProvider)
    {
        var services = CreateDefaultServices();
        var execution = new PluginExecution(Guard.NotNull(serviceProvider), services);
        try
        {
            ConfigureServices(services);
            CheckRegisteredSteps(execution.Context);
            Execute(execution);
        }
        catch (Exception exception)
        {
            throw PluginErrorMapper.Map(execution, exception);
        }
    }

    /// <summary>
    /// Gets the steps this class is registered for, or null for no registration check. The registration check
    /// generator of D365Tools.Analyzers overrides it in every <c>partial</c> plug-in class that declares
    /// <see cref="PluginStepAttribute"/> or <see cref="CustomApiAttribute"/>; do not override it by hand.
    /// </summary>
    protected virtual IReadOnlyList<RegisteredStep>? RegisteredSteps => null;

    /// <summary>
    /// Gets a value indicating whether <see cref="Execute(IServiceProvider)"/> checks the context against
    /// <see cref="RegisteredSteps"/> before <see cref="Execute(PluginExecution)"/> runs (a wrong registration throws
    /// with a <c>plugin.expect.*</c> key). Override with false to opt out and check the context yourself.
    /// </summary>
    protected virtual bool CheckRegistration => true;

    /// <summary>Registers the services of this plug-in. Called once per execution, before <see cref="Execute(PluginExecution)"/>.</summary>
    /// <param name="services">The registrations of the execution.</param>
    protected virtual void ConfigureServices(PluginServices services)
    {
    }

    /// <summary>Runs the plug-in logic.</summary>
    /// <param name="execution">The execution: context, log, organization services and registered services.</param>
    protected abstract void Execute(PluginExecution execution);

    private void CheckRegisteredSteps(IPluginExecutionContext context)
    {
        var steps = RegisteredSteps;
        if (steps is not null && CheckRegistration)
        {
            context.Expect().Registered(steps).Validate();
        }
    }

    private static PluginServices CreateDefaultServices()
    {
        return new PluginServices()
            .Add<IPluginLog>(execution => new PluginLog(
                execution.Get<ITracingService>(),
                execution.ServiceProvider.GetService(typeof(ILogger)) as ILogger))
            .Add(_ => PluginTextCatalog.Instance)
            .Add<ILanguageProvider>(execution => new UserSettingsLanguageProvider(
                execution.AsSystem,
                execution.Context.InitiatingUserId,
                execution.Log));
    }
}
