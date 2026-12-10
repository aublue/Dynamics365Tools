// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.PluginTelemetry;
using NSubstitute;

namespace D365Tools.Testing.Tests;

[TestClass]
public sealed class PluginRunnerTests
{
    private static PluginContextBuilder AccountUpdate()
    {
        return new PluginContextBuilder()
            .Message("Update")
            .Stage(PluginStage.PreOperation)
            .Target(new Account { Id = Guid.NewGuid(), Name = "Before" });
    }

    [TestMethod]
    public void Execute_RunsThePlugin_AndReportsTargetTracesAndOutput()
    {
        var service = Substitute.For<IOrganizationService>();

        var result = PluginRunner.Execute<SamplePlugin>(AccountUpdate().Build(), service, "unsecure", "secure");

        Assert.IsTrue(result.Succeeded);
        Assert.IsNull(result.Exception);
        result.ThrowIfFailed();
        Assert.AreEqual("unsecure", ((Account)result.Target!).Name);
        Assert.AreEqual("secure", result.OutputParameters["Result"]);
        CollectionAssert.AreEqual(new[] { "message=Update depth=1" }, result.Traces.ToArray());
        Assert.AreSame(result.Provider.Tracing.Lines, result.Traces);
    }

    [TestMethod]
    public void Execute_PluginAsksForUserAndSystemServices_AreRecorded()
    {
        var service = Substitute.For<IOrganizationService>();
        var user = Guid.NewGuid();
        var context = AccountUpdate().UserId(user).Build();

        var result = PluginRunner.Execute<SamplePlugin>(context, service, "a", "b");

        result.Provider.Factory.AssertRequestedForUser(user);
        result.Provider.Factory.AssertRequestedForSystem();
        service.Received(1).Update(Arg.Any<Entity>());
    }

    [TestMethod]
    public void Execute_PluginException_IsCaptured()
    {
        var context = AccountUpdate().Message("Fail").Build();

        var result = PluginRunner.Execute<SamplePlugin>(context, Substitute.For<IOrganizationService>());

        Assert.IsFalse(result.Succeeded);
        Assert.IsInstanceOfType<InvalidPluginExecutionException>(result.Exception);
        Assert.AreEqual("failed", result.Exception.Message);
        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => result.ThrowIfFailed());
        Assert.AreSame(result.Exception, thrown.InnerException);
        Assert.AreEqual("The plug-in threw an exception: failed", thrown.Message);
    }

    [TestMethod]
    public void Execute_WithPreparedProvider_UsesItsServices()
    {
        var provider = new FakeServiceProvider(AccountUpdate().Build(), Substitute.For<IOrganizationService>());

        var result = PluginRunner.Execute<SamplePlugin>(provider, "u", "s");

        Assert.AreSame(provider, result.Provider);
        Assert.AreEqual(1, provider.Tracing.Lines.Count);
        Assert.AreEqual(0, provider.Logger.Entries.Count);
    }

    [TestMethod]
    public void Execute_ConfigurationIsPassedToTheMatchingConstructor()
    {
        var context = AccountUpdate().Build();

        var both = PluginRunner.Execute<SamplePlugin>(context, null, "u", "s");
        var single = PluginRunner.Execute<UnsecureOnlyPlugin>(AccountUpdate().Build(), null, "u", "s");
        var none = PluginRunner.Execute<ParameterlessPlugin>(AccountUpdate().Build(), null, "u", "s");

        Assert.AreEqual("u", ((Account)both.Target!).Name);
        Assert.AreEqual("unsecure-only=u", single.Provider.Tracing.Lines[0]);
        Assert.AreEqual("parameterless", none.Provider.Tracing.Lines[0]);
    }

    [TestMethod]
    public void Execute_NullArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginRunner.Execute<SamplePlugin>((FakeServiceProvider)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginRunner.Execute<SamplePlugin>((IPluginExecutionContext7)null!));
    }

    [TestMethod]
    public void Result_TargetIsNull_ForReferencesAndMissingTargets()
    {
        var reference = new PluginContextBuilder()
            .Message("Delete")
            .Target(new EntityReference(Account.EntityLogicalName, Guid.NewGuid()))
            .Build();

        var deleted = PluginRunner.Execute<ParameterlessPlugin>(reference);
        var missing = PluginRunner.Execute<ParameterlessPlugin>(new PluginContextBuilder().Build());

        Assert.IsNull(deleted.Target);
        Assert.IsNull(missing.Target);
    }

    [TestMethod]
    public void Provider_ServesEveryContextVersionAndTheServices()
    {
        var context = new PluginContextBuilder().Build();
        var service = Substitute.For<IOrganizationService>();
        var provider = new FakeServiceProvider(context, service);

        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext2)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext3)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext4)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext5)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext6)));
        Assert.AreSame(context, provider.GetService(typeof(IPluginExecutionContext7)));
        Assert.AreSame(context, provider.GetService(typeof(IExecutionContext)));
        Assert.AreSame(provider.Tracing, provider.GetService(typeof(ITracingService)));
        Assert.AreSame(provider.Factory, provider.GetService(typeof(IOrganizationServiceFactory)));
        Assert.AreSame(provider.Notifications, provider.GetService(typeof(IServiceEndpointNotificationService)));
        Assert.AreSame(provider.Logger, provider.GetService(typeof(ILogger)));
        Assert.AreSame(context, provider.Context);
        Assert.AreSame(service, provider.Factory.CreateOrganizationService(null));
        Assert.IsNull(provider.GetService(typeof(string)));
    }

    [TestMethod]
    public void Provider_WithoutService_FailsClearlyOnFactoryUse()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());

        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => provider.Factory.CreateOrganizationService(null));

        StringAssert.Contains(failure.Message, "No organization service was supplied");
    }

    [TestMethod]
    public void Provider_Add_ReplacesOrExtends()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());
        var tracing = new RecordingTracingService();
        var custom = new object();

        provider.Add<ITracingService>(tracing).Add(custom);

        Assert.AreSame(tracing, provider.GetService(typeof(ITracingService)));
        Assert.AreSame(custom, provider.GetService(typeof(object)));
    }

    [TestMethod]
    public void Provider_NullArguments_AreRejected()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => new FakeServiceProvider(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.GetService(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.Add<object>(null!));
    }

    private sealed class SamplePlugin : IPlugin
    {
        private readonly string? _unsecure;
        private readonly string? _secure;

        public SamplePlugin(string? unsecure, string? secure)
        {
            _unsecure = unsecure;
            _secure = secure;
        }

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext))!;
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService))!;
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory))!;
            if (context.MessageName == "Fail")
            {
                throw new InvalidPluginExecutionException("failed");
            }

            var target = (Entity)context.InputParameters["Target"];
            target[Account.Fields.Name] = _unsecure;
            context.OutputParameters["Result"] = _secure;
            tracing.Trace("message={0} depth={1}", context.MessageName, context.Depth);
            factory.CreateOrganizationService(context.UserId).Update(target);
            factory.CreateOrganizationService(null);
        }
    }

    private sealed class UnsecureOnlyPlugin : IPlugin
    {
        private readonly string? _unsecure;

        public UnsecureOnlyPlugin(string? unsecure)
        {
            _unsecure = unsecure;
        }

        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService))!;
            tracing.Trace("unsecure-only=" + _unsecure);
        }
    }

    private sealed class ParameterlessPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService))!;
            tracing.Trace("parameterless");
        }
    }
}
