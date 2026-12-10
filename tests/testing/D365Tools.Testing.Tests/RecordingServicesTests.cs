// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;

namespace D365Tools.Testing.Tests;

[TestClass]
public sealed class RecordingServicesTests
{
    [TestMethod]
    public void Tracing_RecordsPlainLines()
    {
        var tracing = new RecordingTracingService();

        tracing.Trace("first {0}");
        tracing.Trace("second");

        CollectionAssert.AreEqual(new[] { "first {0}", "second" }, tracing.Lines.ToArray());
    }

    [TestMethod]
    public void Tracing_FormatsArguments_WithInvariantCulture()
    {
        var tracing = new RecordingTracingService();

        tracing.Trace("{0} of {1}: {2}", 1, "two", 1.5);

        Assert.AreEqual("1 of two: 1.5", tracing.Lines[0]);
    }

    [TestMethod]
    public void Tracing_Contains_UsesOrdinalMatching()
    {
        var tracing = new RecordingTracingService();
        tracing.Trace("Hello World");

        Assert.IsTrue(tracing.Contains("World"));
        Assert.IsFalse(tracing.Contains("world"));
        Assert.IsFalse(tracing.Contains("missing"));
    }

    [TestMethod]
    public void Tracing_AssertContains_PassesAndFailsWithTheRecordedLines()
    {
        var tracing = new RecordingTracingService();
        tracing.Trace("alpha");
        tracing.Trace("beta");

        tracing.AssertContains("alpha");
        var failure = Assert.ThrowsExactly<FakeAssertionException>(() => tracing.AssertContains("gamma"));

        Assert.AreEqual("Expected a trace line containing 'gamma'. Recorded: alpha | beta", failure.Message);
    }

    [TestMethod]
    public void Tracing_AssertDoesNotContain_PassesAndFails()
    {
        var tracing = new RecordingTracingService();
        tracing.AssertDoesNotContain("alpha");
        tracing.Trace("alpha");

        var failure = Assert.ThrowsExactly<FakeAssertionException>(() => tracing.AssertDoesNotContain("alpha"));

        tracing.AssertDoesNotContain("beta");
        Assert.AreEqual("Expected no trace line containing 'alpha'. Recorded: alpha", failure.Message);
    }

    [TestMethod]
    public void Tracing_AssertLineCount_PassesAndFails()
    {
        var tracing = new RecordingTracingService();
        var empty = Assert.ThrowsExactly<FakeAssertionException>(() => tracing.AssertLineCount(1));
        tracing.AssertLineCount(0);
        tracing.Trace("a");

        tracing.AssertLineCount(1);
        var failure = Assert.ThrowsExactly<FakeAssertionException>(() => tracing.AssertLineCount(2));

        Assert.AreEqual("Expected 2 trace lines but found 1. Recorded: a", failure.Message);
        Assert.AreEqual("Expected 1 trace lines but found 0. Recorded: (none)", empty.Message);
    }

    [TestMethod]
    public void Tracing_Clear_RemovesLines()
    {
        var tracing = new RecordingTracingService();
        tracing.Trace("a");

        tracing.Clear();

        Assert.AreEqual(0, tracing.Lines.Count);
    }

    [TestMethod]
    public void Factory_ReturnsTheSuppliedService_AndRecordsRequests()
    {
        var service = Substitute.For<IOrganizationService>();
        var factory = new RecordingOrganizationServiceFactory(service);
        var user = Guid.NewGuid();

        var forUser = factory.CreateOrganizationService(user);
        var forSystem = factory.CreateOrganizationService(null);

        Assert.AreSame(service, forUser);
        Assert.AreSame(service, forSystem);
        CollectionAssert.AreEqual(new Guid?[] { user, null }, factory.Requests.ToArray());
    }

    [TestMethod]
    public void Factory_TracksDistinctUsersAndSystemSeparately()
    {
        var service = Substitute.For<IOrganizationService>();
        var factory = new RecordingOrganizationServiceFactory(service);
        var user = Guid.NewGuid();
        Assert.IsFalse(factory.SystemWasRequested);
        Assert.AreEqual(0, factory.RequestedUserIds.Count);

        factory.CreateOrganizationService(user);
        factory.CreateOrganizationService(user);

        CollectionAssert.AreEqual(new[] { user }, factory.RequestedUserIds.ToArray());
        Assert.IsFalse(factory.SystemWasRequested);
        factory.CreateOrganizationService(null);
        Assert.IsTrue(factory.SystemWasRequested);
        Assert.AreEqual(1, factory.RequestedUserIds.Count);
    }

    [TestMethod]
    public void Factory_PerUserResolver_PicksTheService()
    {
        var userService = Substitute.For<IOrganizationService>();
        var systemService = Substitute.For<IOrganizationService>();
        var user = Guid.NewGuid();
        var factory = new RecordingOrganizationServiceFactory(id => id.HasValue ? userService : systemService);

        Assert.AreSame(userService, factory.CreateOrganizationService(user));
        Assert.AreSame(systemService, factory.CreateOrganizationService(null));
    }

    [TestMethod]
    public void Factory_AssertRequestedForUser_PassesAndFails()
    {
        var factory = new RecordingOrganizationServiceFactory(Substitute.For<IOrganizationService>());
        var user = Guid.NewGuid();
        var none = Assert.ThrowsExactly<FakeAssertionException>(() => factory.AssertRequestedForUser(user));
        factory.CreateOrganizationService(user);
        factory.CreateOrganizationService(null);

        factory.AssertRequestedForUser(user);
        var other = Guid.NewGuid();
        var failure = Assert.ThrowsExactly<FakeAssertionException>(() => factory.AssertRequestedForUser(other));

        StringAssert.Contains(failure.Message, other.ToString());
        StringAssert.Contains(failure.Message, user + ", system");
        StringAssert.Contains(none.Message, "(none)");
    }

    [TestMethod]
    public void Factory_AssertRequestedForSystem_PassesAndFails()
    {
        var factory = new RecordingOrganizationServiceFactory(Substitute.For<IOrganizationService>());
        factory.CreateOrganizationService(Guid.NewGuid());

        var failure = Assert.ThrowsExactly<FakeAssertionException>(() => factory.AssertRequestedForSystem());
        factory.CreateOrganizationService(null);

        factory.AssertRequestedForSystem();
        StringAssert.Contains(failure.Message, "system user");
    }

    [TestMethod]
    public void Factory_NullArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordingOrganizationServiceFactory((IOrganizationService)null!));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new RecordingOrganizationServiceFactory((Func<Guid?, IOrganizationService>)null!));
    }

    [TestMethod]
    public void Notifications_RecordCallsAndReturnTheConfiguredResponse()
    {
        var notifications = new RecordingNotificationService();
        var endpoint = new EntityReference("serviceendpoint", Guid.NewGuid());
        var context = new PluginContextBuilder().Build();
        Assert.AreEqual(string.Empty, notifications.Response);

        var empty = notifications.Execute(endpoint, context);
        notifications.Response = "ok";
        var response = notifications.Execute(endpoint, context);

        Assert.AreEqual(string.Empty, empty);
        Assert.AreEqual("ok", response);
        Assert.AreEqual(2, notifications.Calls.Count);
        Assert.AreSame(endpoint, notifications.Calls[0].Endpoint);
        Assert.AreSame(context, notifications.Calls[0].Context);
    }
}
