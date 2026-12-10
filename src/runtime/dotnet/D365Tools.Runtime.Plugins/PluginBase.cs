// SPDX-License-Identifier: MIT

using System;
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
            Execute(execution);
        }
        catch (Exception exception)
        {
            throw PluginErrorMapper.Map(execution, exception);
        }
    }

    /// <summary>Registers the services of this plug-in. Called once per execution, before <see cref="Execute(PluginExecution)"/>.</summary>
    /// <param name="services">The registrations of the execution.</param>
    protected virtual void ConfigureServices(PluginServices services)
    {
    }

    /// <summary>Runs the plug-in logic.</summary>
    /// <param name="execution">The execution: context, log, organization services and registered services.</param>
    protected abstract void Execute(PluginExecution execution);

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
