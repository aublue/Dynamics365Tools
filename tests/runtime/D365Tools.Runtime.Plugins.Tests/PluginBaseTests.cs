// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.PluginTelemetry;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class PluginBaseTests
{
    private static readonly TranslationKey ProjectKey = new TranslationKey("acme.credit.tooHigh");

    private static IOrganizationService ServiceWithLanguage(Guid userId, object? languageId)
    {
        var service = Substitute.For<IOrganizationService>();
        var settings = new Entity("usersettings", userId);
        if (languageId is not null)
        {
            settings.Attributes["uilanguageid"] = languageId;
        }

        service.Retrieve("usersettings", userId, Arg.Is<ColumnSet>(c => c.Columns.SequenceEqual(new[] { "uilanguageid" })))
            .Returns(settings);
        return service;
    }

    private static FakePluginExecutionContext ContextFor(Guid initiatingUser)
    {
        return new PluginContextBuilder().Message(PluginMessage.Update).InitiatingUserId(initiatingUser).Build();
    }

    [TestMethod]
    public void KeyedError_IsTranslatedIntoTheLanguageOfTheInitiatingUser()
    {
        var user = Guid.NewGuid();
        var service = ServiceWithLanguage(user, 1031);

        var result = PluginRunner.Execute<MissingTargetPlugin>(ContextFor(user), service);

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual("Dem Plug-in wurde kein Ziel übergeben. (plugin.target.missing)", result.Exception.Message);
        Assert.IsNull(result.Exception.InnerException);
        result.Provider.Factory.AssertRequestedForSystem();
        service.Received(1).Retrieve("usersettings", user, Arg.Any<ColumnSet>());
    }

    [TestMethod]
    public void KeyedError_EnglishUser_GetsEnglishText()
    {
        var user = Guid.NewGuid();

        var result = PluginRunner.Execute<MissingTargetPlugin>(ContextFor(user), ServiceWithLanguage(user, 1033));

        Assert.AreEqual("No target was passed to the plug-in. (plugin.target.missing)", result.Exception!.Message);
    }

    [TestMethod]
    public void KeyedError_UnknownOrMissingLanguage_FallsBackToEnglish()
    {
        var user = Guid.NewGuid();

        var unknown = PluginRunner.Execute<MissingTargetPlugin>(ContextFor(user), ServiceWithLanguage(user, 9999));
        var missing = PluginRunner.Execute<MissingTargetPlugin>(ContextFor(user), ServiceWithLanguage(user, null));

        Assert.AreEqual("No target was passed to the plug-in. (plugin.target.missing)", unknown.Exception!.Message);
        Assert.AreEqual("No target was passed to the plug-in. (plugin.target.missing)", missing.Exception!.Message);
    }

    [TestMethod]
    public void KeyedError_SettingsCannotBeRead_FallsBackToEnglishAndLogsAWarning()
    {
        var user = Guid.NewGuid();
        var service = Substitute.For<IOrganizationService>();
        service.Retrieve(default!, default, default!).ReturnsForAnyArgs(_ => throw new InvalidOperationException("no access"));

        var result = PluginRunner.Execute<MissingTargetPlugin>(ContextFor(user), service);

        Assert.AreEqual("No target was passed to the plug-in. (plugin.target.missing)", result.Exception!.Message);
        result.Provider.Tracing.AssertContains("warning plugin.languageUnavailable userId=" + user);
        result.Provider.Tracing.AssertContains("no access");
    }

    [TestMethod]
    public void KeyedError_IsLoggedWithCodeAndArguments()
    {
        var result = PluginRunner.Execute<ProjectErrorPlugin>(ContextFor(Guid.NewGuid()), Substitute.For<IOrganizationService>());

        var line = result.Provider.Tracing.Lines.Single(l => l.StartsWith("error plugin.failed", StringComparison.Ordinal));
        StringAssert.StartsWith(line, "error plugin.failed errorCode=acme.credit.tooHigh limit=1000\nD365Tools.Runtime.Errors.D365Exception");
        var entry = result.Provider.Logger.At(LogLevel.Error).Single();
        Assert.AreEqual("plugin.failed errorCode={errorCode} limit={limit}", entry.Message);
        CollectionAssert.AreEqual(new object[] { "acme.credit.tooHigh", 1000 }, entry.Args);
        Assert.IsInstanceOfType<D365Exception>(entry.Exception);
    }

    [TestMethod]
    public void ProjectCatalog_IsUsedFirst_AndRuntimeTextsStayAvailable()
    {
        var context = ContextFor(Guid.NewGuid());
        var provider = new FakeServiceProvider(context, Substitute.For<IOrganizationService>());

        var project = PluginRunner.Execute<ProjectErrorPlugin>(provider);
        var runtime = PluginRunner.Execute<ProjectErrorPlugin>(ContextFor(Guid.NewGuid()), Substitute.For<IOrganizationService>(), "runtime");

        Assert.AreEqual("Limit 1000 überschritten. (acme.credit.tooHigh)", project.Exception!.Message);
        Assert.AreEqual("Dem Plug-in wurde kein Ziel übergeben. (plugin.target.missing)", runtime.Exception!.Message);
    }

    [TestMethod]
    public void UnexpectedError_ShowsOnlyTheGenericKeyedText()
    {
        var context = ContextFor(Guid.NewGuid());
        var service = Substitute.For<IOrganizationService>();

        var result = PluginRunner.Execute<CrashingPlugin>(context, service);

        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual(
            "An unexpected error occurred. Contact your administrator and quote the correlation id " + context.CorrelationId + ". (plugin.unexpected)",
            result.Exception.Message);
        Assert.IsNull(result.Exception.InnerException);
        Assert.IsFalse(result.Exception.Message.Contains("secret detail", StringComparison.Ordinal));
        result.Provider.Tracing.AssertContains("error plugin.failed errorCode=plugin.unexpected correlationId=" + context.CorrelationId);
        result.Provider.Tracing.AssertContains("System.InvalidOperationException: secret detail");
    }

    [TestMethod]
    public void UnexpectedError_InConfigureServices_IsMappedToo()
    {
        var result = PluginRunner.Execute<BrokenConfigurationPlugin>(ContextFor(Guid.NewGuid()), Substitute.For<IOrganizationService>());

        StringAssert.EndsWith(result.Exception!.Message, "(plugin.unexpected)");
    }

    [TestMethod]
    public void Success_RunsWithServicesConfigurationAndIdentities()
    {
        var user = Guid.NewGuid();
        var initiator = Guid.NewGuid();
        var context = Contexts.AccountUpdate().UserId(user).InitiatingUserId(initiator).Build();
        var service = Substitute.For<IOrganizationService>();

        var result = PluginRunner.Execute<ServicePlugin>(context, service, "unsecure", "secure");

        result.ThrowIfFailed();
        Assert.AreEqual("unsecure|secure|greeting", ((Account)result.Target!).Description);
        result.Provider.Factory.AssertRequestedForUser(user);
        result.Provider.Factory.AssertRequestedForUser(initiator);
        result.Provider.Factory.AssertRequestedForSystem();
        Assert.AreEqual(3, result.Provider.Factory.Requests.Count);
        result.Provider.Tracing.AssertContains("info account.described name=New name");
        service.DidNotReceiveWithAnyArgs().Retrieve(default!, default, default!);
    }

    [TestMethod]
    public void Success_WithoutConfiguration_HasNullConfiguration()
    {
        var result = PluginRunner.Execute<ConfigurationEchoPlugin>(ContextFor(Guid.NewGuid()));

        result.ThrowIfFailed();
        Assert.AreEqual("null|null", result.OutputParameters["config"]);
    }

    [TestMethod]
    public void FixedLanguageProvider_ReplacesTheUserSettingsLookup()
    {
        var service = Substitute.For<IOrganizationService>();

        var result = PluginRunner.Execute<GermanPlugin>(ContextFor(Guid.NewGuid()), service);

        Assert.AreEqual("Dem Plug-in wurde kein Ziel übergeben. (plugin.target.missing)", result.Exception!.Message);
        Assert.AreEqual(0, result.Provider.Factory.Requests.Count);
    }

    [TestMethod]
    public void Execute_NullProvider_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfigurationEchoPlugin().Execute(null!));
    }

    [TestMethod]
    public void Execute_ProviderWithoutContext_Throws()
    {
        var provider = Substitute.For<IServiceProvider>();

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new ConfigurationEchoPlugin().Execute(provider));
        Assert.AreEqual("The service provider serves no IPluginExecutionContext.", exception.Message);
    }

    private sealed class MissingTargetPlugin : PluginBase
    {
        protected override void Execute(PluginExecution execution)
        {
            execution.Context.GetTarget<Account>();
        }
    }

    private sealed class ProjectErrorPlugin : PluginBase
    {
        public ProjectErrorPlugin(string? unsecure, string? secure)
            : base(unsecure, secure)
        {
        }

        protected override void ConfigureServices(PluginServices services)
        {
            services.Add<ITranslationCatalog>(_ => new InMemoryTranslationCatalog(new[]
            {
                new TranslationEntry("en", ProjectKey, "Limit {limit} exceeded."),
                new TranslationEntry("de", ProjectKey, "Limit {limit} überschritten."),
            }));
            services.Add<ILanguageProvider>(_ => new FixedLanguage("de"));
        }

        protected override void Execute(PluginExecution execution)
        {
            if (UnsecureConfiguration == "runtime")
            {
                execution.Context.GetTarget<Account>();
            }

            throw new D365Exception(ProjectKey, new TranslationArgument("limit", 1000));
        }
    }

    private sealed class CrashingPlugin : PluginBase
    {
        protected override void Execute(PluginExecution execution)
        {
            throw new InvalidOperationException("secret detail");
        }
    }

    private sealed class BrokenConfigurationPlugin : PluginBase
    {
        protected override void ConfigureServices(PluginServices services)
        {
            throw new InvalidOperationException("broken");
        }

        protected override void Execute(PluginExecution execution)
        {
        }
    }

    private sealed class GermanPlugin : PluginBase
    {
        protected override void ConfigureServices(PluginServices services)
        {
            services.Add<ILanguageProvider>(_ => new FixedLanguage("de"));
        }

        protected override void Execute(PluginExecution execution)
        {
            execution.Context.GetTarget<Account>();
        }
    }

    private sealed class ConfigurationEchoPlugin : PluginBase
    {
        protected override void Execute(PluginExecution execution)
        {
            execution.Context.SetOutput("config", (UnsecureConfiguration ?? "null") + "|" + (SecureConfiguration ?? "null"));
        }
    }

    private sealed class ServicePlugin : PluginBase
    {
        public ServicePlugin(string? unsecure, string? secure)
            : base(unsecure, secure)
        {
        }

        protected override void ConfigureServices(PluginServices services)
        {
            services.Add<IGreeting>(execution => new Greeting(execution.AsUser()));
        }

        protected override void Execute(PluginExecution execution)
        {
            var target = execution.Context.GetTarget<Account>();
            Assert.AreSame(execution.Get<IGreeting>(), execution.Get<IGreeting>());
            execution.AsInitiatingUser();
            execution.AsSystem();
            target.Description = UnsecureConfiguration + "|" + SecureConfiguration + "|" + execution.Get<IGreeting>().Text;
            execution.Log.LogInformation("account.described", new LogProperty("name", target.Name));
        }
    }

    private interface IGreeting
    {
        string Text { get; }
    }

    private sealed class Greeting : IGreeting
    {
        public Greeting(IOrganizationService service)
        {
            Assert.IsNotNull(service);
        }

        public string Text => "greeting";
    }

    private sealed class FixedLanguage : ILanguageProvider
    {
        private readonly string _language;

        public FixedLanguage(string language)
        {
            _language = language;
        }

        public string? GetLanguage() => _language;
    }
}
