// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Alm;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Packaging;
using D365Tools.ConfigData;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Logging;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.TokenCache;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace D365Tools.Cli;

/// <summary>Wires the connection component (all providers, profile store, secret resolver, keyring token cache) and the commands.</summary>
internal static class CompositionRoot
{
    /// <summary>Builds the service provider of one run.</summary>
    /// <param name="streams">The writers.</param>
    /// <param name="environment">The process environment.</param>
    /// <param name="configure">Replaces services after the defaults are registered; a seam for tests.</param>
    /// <returns>The service provider; the caller disposes it.</returns>
    public static ServiceProvider Build(CliStreams streams, IEnvironmentVariables environment, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        AddInfrastructure(services, streams, environment);
        AddConnection(services);
        services.AddSingleton<IGeneratorRunner, GeneratorRunner>();
        services.AddSingleton<ProfileCommands>();
        services.AddSingleton<AuthCommands>();
        services.AddSingleton<GenCommand>();
        services.AddSingleton<SolutionCommands>();
        services.AddSingleton<PluginCommand>();
        services.AddSingleton<IWorkingDirectory, ProcessWorkingDirectory>();
        services.AddSingleton<NewCommand>();
        AddAlm(services);
        services.AddSingleton<IConfigDataService, ConfigDataService>();
        services.AddSingleton<DataCommands>();
        services.AddSingleton<CommandTree>();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static void AddInfrastructure(ServiceCollection services, CliStreams streams, IEnvironmentVariables environment)
    {
        services.AddSingleton(streams);
        services.AddSingleton(environment);
        services.AddSingleton<CliRuntime>();
        services.AddSingleton<GlobalOptions>();
        services.AddSingleton<CommandRunner>();
        services.AddSingleton<ErrorReporter>();
        services.AddSingleton(_ => EnglishCatalog.CreateTranslator());
        services.AddSingleton<ILoggerFactory>(provider =>
            new LoggerFactory([new StderrLoggerProvider(provider.GetRequiredService<CliStreams>(), provider.GetRequiredService<CliRuntime>())]));
        services.AddSingleton<ILogger>(provider => new RedactingLogger(provider.GetRequiredService<ILoggerFactory>().CreateLogger("dvt")));
        services.AddSingleton<IDeviceCodePresenter, ConsoleDeviceCodePresenter>();
    }

    private static void AddAlm(ServiceCollection services)
    {
        services.AddSingleton<ISolutionPackager>(provider => new PacSolutionPackager(provider.GetRequiredService<IProcessRunner>()));
        services.AddSingleton<ILockStoreFactory, EnvironmentVariableLockStoreFactory>();
        services.AddSingleton<IAlmClock, SystemAlmClock>();
        services.AddSingleton(ImportPolling.Default);
        services.AddSingleton<IAlmService, AlmService>();
        services.AddSingleton<AlmCommands>();
    }

    private static void AddConnection(ServiceCollection services)
    {
        services.AddSingleton<ConfigurationPaths>();
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<ISecretSource>(provider => new EnvironmentSecretSource(provider.GetRequiredService<IEnvironmentVariables>()));
        services.AddSingleton<ISecretSource>(provider => new KeyringSecretSource(provider.GetRequiredService<IProcessRunner>()));
        services.AddSingleton<ISecretResolver>(provider => new SecretResolver(provider.GetServices<ISecretSource>()));
        services.AddSingleton<ICertificateLoader>(provider => new CertificateLoader(provider.GetRequiredService<ISecretResolver>()));
        services.AddSingleton<IConnectionProfileStore>(provider =>
            new JsonFileConnectionProfileStore(provider.GetRequiredService<ConfigurationPaths>().ProfileFile()));
        services.AddSingleton<ITokenCachePersistence>(provider => new KeyringTokenCachePersistence(
            TokenCacheOptions.FromEnvironment(provider.GetRequiredService<ConfigurationPaths>(), provider.GetRequiredService<IEnvironmentVariables>()),
            new MsalCacheStorageFactory(),
            provider.GetRequiredService<ILogger>()));
        services.AddSingleton<IIdentityClientFactory>(provider => new MsalIdentityClientFactory(
            new MsalOptions(),
            provider.GetRequiredService<ITokenCachePersistence>(),
            provider.GetRequiredService<ILogger>()));
        services.AddSingleton<IReadOnlyList<IAuthenticationProvider>>(provider => AuthenticationProviders.CreateAll(
            provider.GetRequiredService<IIdentityClientFactory>(),
            provider.GetRequiredService<ISecretResolver>(),
            provider.GetRequiredService<ICertificateLoader>(),
            provider.GetRequiredService<IEnvironmentVariables>(),
            provider.GetRequiredService<IDeviceCodePresenter>(),
            provider.GetRequiredService<ILogger>()));
        services.AddSingleton<ITokenProviderFactory>(provider =>
            new TokenProviderFactory(provider.GetRequiredService<IReadOnlyList<IAuthenticationProvider>>()));
        services.AddSingleton<IServiceClientBuilder>(provider => new ServiceClientBuilder(new VerboseOnlyLogger(provider.GetRequiredService<ILogger>(), provider.GetRequiredService<CliRuntime>())));
        services.AddSingleton<IServiceConnector>(provider => new WindowsServiceConnector(provider.GetRequiredService<ISecretResolver>()));
        services.AddSingleton<IDataverseConnectionFactory, DataverseConnectionFactory>();
    }
}
