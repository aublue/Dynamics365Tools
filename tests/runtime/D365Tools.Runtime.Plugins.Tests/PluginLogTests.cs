// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class PluginLogTests
{
    [TestMethod]
    public void LogInformation_WritesOneStructuredLine()
    {
        var tracing = new RecordingTracingService();
        var logger = new RecordingLogger();

        new PluginLog(tracing, logger).LogInformation("account.checked", new LogProperty("name", "A {b}"), new LogProperty("score", 1.5));

        CollectionAssert.AreEqual(new[] { "info account.checked name=A {b} score=1.5" }, tracing.Lines.ToArray());
        var entry = logger.Entries.Single();
        Assert.AreEqual(LogLevel.Information, entry.Level);
        Assert.AreEqual("account.checked name={name} score={score}", entry.Message);
        CollectionAssert.AreEqual(new object[] { "A {b}", 1.5 }, entry.Args);
        Assert.IsNull(entry.Exception);
    }

    [TestMethod]
    public void LogWarning_AppendsTheException()
    {
        var tracing = new RecordingTracingService();
        var logger = new RecordingLogger();
        var exception = new InvalidOperationException("boom");

        new PluginLog(tracing, logger).LogWarning("lookup.failed", exception, new LogProperty("value", null));

        Assert.AreEqual("warning lookup.failed value=\n" + exception, tracing.Lines.Single());
        Assert.AreEqual(LogLevel.Warning, logger.Entries.Single().Level);
        Assert.AreSame(exception, logger.Entries.Single().Exception);
    }

    [TestMethod]
    public void LogError_WithoutPropertiesOrLogger()
    {
        var tracing = new RecordingTracingService();

        new PluginLog(tracing, null).LogError("failed", null);
        new PluginLog(tracing, null).LogError("failed", null, null!);

        CollectionAssert.AreEqual(new[] { "error failed", "error failed" }, tracing.Lines.ToArray());
    }

    [TestMethod]
    public void LogError_RecordsTheLevel()
    {
        var logger = new RecordingLogger();

        new PluginLog(new RecordingTracingService(), logger).LogError("failed", null);

        Assert.AreEqual(LogLevel.Error, logger.Entries.Single().Level);
        Assert.AreEqual("failed", logger.Entries.Single().Message);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PluginLog(null!, null));
        var log = new PluginLog(new RecordingTracingService(), null);
        Assert.ThrowsExactly<ArgumentException>(() => log.LogInformation(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LogProperty(null!, 1));
        Assert.ThrowsExactly<ArgumentException>(() => new LogProperty(string.Empty, 1));
    }

    [TestMethod]
    public void LogProperty_KeepsNameAndValue()
    {
        var property = new LogProperty("name", 3);

        Assert.AreEqual("name", property.Name);
        Assert.AreEqual(3, property.Value);
    }
}
