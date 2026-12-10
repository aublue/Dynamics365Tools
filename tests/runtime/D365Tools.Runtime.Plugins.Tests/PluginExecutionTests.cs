// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class PluginExecutionTests
{
    [TestMethod]
    public void Constructor_ExposesProviderAndContext()
    {
        var context = new PluginContextBuilder().Build();
        var provider = new FakeServiceProvider(context);

        var execution = Executions.Create(provider);

        Assert.AreSame(provider, execution.ServiceProvider);
        Assert.AreSame(context, execution.Context);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => new PluginExecution(null!, new PluginServices()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PluginExecution(provider, null!));
    }

    [TestMethod]
    public void AsUser_SameUserAsInitiator_IsOneServiceRequestedOnce()
    {
        var user = Guid.NewGuid();
        var context = new PluginContextBuilder().UserId(user).Build();
        var provider = new FakeServiceProvider(context, Substitute.For<IOrganizationService>());
        var execution = Executions.Create(provider);

        var first = execution.AsUser();

        Assert.AreSame(first, execution.AsUser());
        Assert.AreSame(first, execution.AsInitiatingUser());
        CollectionAssert.AreEqual(new Guid?[] { user }, provider.Factory.Requests.ToList());
    }

    [TestMethod]
    public void AsSystem_IsRequestedOnceWithoutUser()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build(), Substitute.For<IOrganizationService>());
        var execution = Executions.Create(provider);

        Assert.AreSame(execution.AsSystem(), execution.AsSystem());

        Assert.AreEqual(1, provider.Factory.Requests.Count);
        Assert.IsTrue(provider.Factory.SystemWasRequested);
    }

    [TestMethod]
    public void Identities_PickTheMatchingService()
    {
        var user = Guid.NewGuid();
        var initiator = Guid.NewGuid();
        var userService = Substitute.For<IOrganizationService>();
        var initiatorService = Substitute.For<IOrganizationService>();
        var systemService = Substitute.For<IOrganizationService>();
        var context = new PluginContextBuilder().UserId(user).InitiatingUserId(initiator).Build();
        var provider = new FakeServiceProvider(context);
        provider.Add<IOrganizationServiceFactory>(new RecordingOrganizationServiceFactory(id =>
            id == user ? userService : id == initiator ? initiatorService : systemService));
        var execution = Executions.Create(provider);

        Assert.AreSame(userService, execution.AsUser());
        Assert.AreSame(initiatorService, execution.AsInitiatingUser());
        Assert.AreSame(systemService, execution.AsSystem());
    }

    [TestMethod]
    public void Get_RegisteredService_IsCreatedOncePerExecution()
    {
        var calls = 0;
        var services = new PluginServices().Add<ICounter>(_ => new Counter(++calls));
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());

        var first = Executions.Create(provider, services);
        var second = Executions.Create(provider, services);

        Assert.AreEqual(1, first.Get<ICounter>().Value);
        Assert.AreSame(first.Get<ICounter>(), first.Get<ICounter>());
        Assert.AreEqual(2, second.Get<ICounter>().Value);
    }

    [TestMethod]
    public void Get_FactoryReceivesTheExecution()
    {
        PluginExecution? received = null;
        var services = new PluginServices().Add<ICounter>(e =>
        {
            received = e;
            return new Counter(0);
        });
        var execution = Executions.Create(new FakeServiceProvider(new PluginContextBuilder().Build()), services);

        execution.Get<ICounter>();

        Assert.AreSame(execution, received);
    }

    [TestMethod]
    public void Get_PlatformService_ComesFromTheProvider()
    {
        var provider = new FakeServiceProvider(new PluginContextBuilder().Build());

        Assert.AreSame(provider.Tracing, Executions.Create(provider).Get<ITracingService>());
    }

    [TestMethod]
    public void Get_RegistrationWinsOverThePlatform()
    {
        var tracing = Substitute.For<ITracingService>();
        var services = new PluginServices().Add(_ => tracing);

        var execution = Executions.Create(new FakeServiceProvider(new PluginContextBuilder().Build()), services);

        Assert.AreSame(tracing, execution.Get<ITracingService>());
    }

    [TestMethod]
    public void Get_Unknown_ThrowsWithTheTypeName()
    {
        var execution = Executions.Create(new FakeServiceProvider(new PluginContextBuilder().Build()));

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => execution.Get<ICounter>());

        Assert.AreEqual("No service of type " + typeof(ICounter).FullName + " is registered or served by the platform.", exception.Message);
    }

    [TestMethod]
    public void Log_IsTheRegisteredLog()
    {
        var log = Substitute.For<IPluginLog>();
        var services = new PluginServices().Add(_ => log);

        Assert.AreSame(log, Executions.Create(new FakeServiceProvider(new PluginContextBuilder().Build()), services).Log);
    }

    [TestMethod]
    public void Services_ContainsAndNullFactory()
    {
        var services = new PluginServices();

        Assert.IsFalse(services.Contains<ICounter>());
        Assert.AreSame(services, services.Add<ICounter>(_ => new Counter(1)));
        Assert.IsTrue(services.Contains<ICounter>());
        Assert.ThrowsExactly<ArgumentNullException>(() => services.Add<ICounter>(null!));
    }

    public interface ICounter
    {
        int Value { get; }
    }

    private sealed class Counter : ICounter
    {
        public Counter(int value)
        {
            Value = value;
        }

        public int Value { get; }
    }
}
