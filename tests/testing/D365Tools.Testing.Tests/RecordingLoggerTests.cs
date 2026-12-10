// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk.PluginTelemetry;

namespace D365Tools.Testing.Tests;

[TestClass]
public sealed class RecordingLoggerTests
{
    private static readonly Exception Failure = new InvalidOperationException("boom");

    [TestMethod]
    public void ShortcutsForEveryLevel_RecordLevelMessageAndException()
    {
        var logger = new RecordingLogger();
        var eventId = new EventId(7);

        logger.LogTrace("t", 1);
        logger.LogTrace(Failure, "t");
        logger.LogTrace(eventId, "t");
        logger.LogTrace(eventId, Failure, "t");
        logger.LogDebug("d");
        logger.LogDebug(Failure, "d");
        logger.LogDebug(eventId, "d");
        logger.LogDebug(eventId, Failure, "d");
        logger.LogInformation("i");
        logger.LogInformation(Failure, "i");
        logger.LogInformation(eventId, "i");
        logger.LogInformation(eventId, Failure, "i");
        logger.LogWarning("w");
        logger.LogWarning(Failure, "w");
        logger.LogWarning(eventId, "w");
        logger.LogWarning(eventId, Failure, "w");
        logger.LogError("e");
        logger.LogError(Failure, "e");
        logger.LogError(eventId, "e");
        logger.LogError(eventId, Failure, "e");
        logger.LogCritical("c");
        logger.LogCritical(Failure, "c");
        logger.LogCritical(eventId, "c");
        logger.LogCritical(eventId, Failure, "c");

        Assert.AreEqual(24, logger.Entries.Count);
        AssertGroup(logger, 0, LogLevel.Trace, "t", eventId);
        AssertGroup(logger, 4, LogLevel.Debug, "d", eventId);
        AssertGroup(logger, 8, LogLevel.Information, "i", eventId);
        AssertGroup(logger, 12, LogLevel.Warning, "w", eventId);
        AssertGroup(logger, 16, LogLevel.Error, "e", eventId);
        AssertGroup(logger, 20, LogLevel.Critical, "c", eventId);
        CollectionAssert.AreEqual(new object[] { 1 }, logger.Entries[0].Args);
        Assert.AreEqual(4, logger.At(LogLevel.Warning).Count);
        Assert.AreEqual(0, logger.At(LogLevel.None).Count);
    }

    [TestMethod]
    public void GenericLogOverloads_Record()
    {
        var logger = new RecordingLogger();
        var eventId = new EventId(3);

        logger.Log(LogLevel.Warning, "plain");
        logger.Log(LogLevel.Error, Failure, "with exception");
        logger.Log(LogLevel.Debug, eventId, "with event");
        logger.Log(LogLevel.Critical, eventId, Failure, "with both");

        Assert.AreEqual("plain", logger.Entries[0].Message);
        Assert.IsNull(logger.Entries[0].Exception);
        Assert.IsNull(logger.Entries[0].EventId);
        Assert.AreSame(Failure, logger.Entries[1].Exception);
        Assert.AreSame(eventId, logger.Entries[2].EventId);
        Assert.AreEqual(LogLevel.Critical, logger.Entries[3].Level);
        Assert.AreSame(Failure, logger.Entries[3].Exception);
        Assert.AreSame(eventId, logger.Entries[3].EventId);
    }

    [TestMethod]
    public void StateLog_UsesTheFormatter_OrTheStateText()
    {
        var logger = new RecordingLogger();

        logger.Log(LogLevel.Information, new EventId(1), 42, null!, (state, _) => "state " + state);
        logger.Log(LogLevel.Information, new EventId(1), 43, null!, null!);
        logger.Log<object>(LogLevel.Information, new EventId(1), null!, null!, null!);

        Assert.AreEqual("state 42", logger.Entries[0].Message);
        Assert.AreEqual("43", logger.Entries[1].Message);
        Assert.AreEqual(string.Empty, logger.Entries[2].Message);
        Assert.AreEqual(0, logger.Entries[0].Args.Length);
    }

    [TestMethod]
    public void Metrics_AreRecorded()
    {
        var logger = new RecordingLogger();

        logger.LogMetric("plain", 5);
        logger.LogMetric("tagged", new Dictionary<string, string> { ["k"] = "v" }, 6);

        Assert.AreEqual("plain", logger.Metrics[0].Name);
        Assert.AreEqual(5, logger.Metrics[0].Value);
        Assert.IsNull(logger.Metrics[0].Properties);
        Assert.AreEqual(6, logger.Metrics[1].Value);
        Assert.AreEqual("v", logger.Metrics[1].Properties!["k"]);
    }

    [TestMethod]
    public void CustomProperties_AreRecordedAndReplaced()
    {
        var logger = new RecordingLogger();

        logger.AddCustomProperty("a", "1");
        logger.AddCustomProperty("a", "2");

        Assert.AreEqual("2", logger.CustomProperties["a"]);
        Assert.AreEqual(1, logger.CustomProperties.Count);
    }

    [TestMethod]
    public void Execute_RunsTheActionAndRecordsTheName()
    {
        var logger = new RecordingLogger();
        var ran = false;

        logger.Execute("step", () => ran = true);

        Assert.IsTrue(ran);
        CollectionAssert.AreEqual(new[] { "step" }, logger.ExecutedOperations.ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_RunsTheActionAndRecordsTheName()
    {
        var logger = new RecordingLogger();
        var ran = false;

        await logger.ExecuteAsync("async step", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });

        Assert.IsTrue(ran);
        CollectionAssert.AreEqual(new[] { "async step" }, logger.ExecutedOperations.ToArray());
    }

    [TestMethod]
    public void Execute_NullAction_IsRejected()
    {
        var logger = new RecordingLogger();

        Assert.ThrowsExactly<ArgumentNullException>(() => logger.Execute("x", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => logger.ExecuteAsync("x", null!));
    }

    [TestMethod]
    public void Scopes_AreDisposable_AndEverythingIsEnabled()
    {
        var logger = new RecordingLogger();

        using (var formatted = logger.BeginScope("scope {0}", 1))
        using (var stateful = logger.BeginScope(5))
        {
            Assert.IsNotNull(formatted);
            Assert.IsNotNull(stateful);
            Assert.IsTrue(logger.IsEnabled(LogLevel.Trace));
        }

        Assert.AreEqual(0, logger.Entries.Count);
    }

    private static void AssertGroup(RecordingLogger logger, int start, LogLevel level, string message, EventId eventId)
    {
        for (var index = start; index < start + 4; index++)
        {
            Assert.AreEqual(level, logger.Entries[index].Level);
            Assert.AreEqual(message, logger.Entries[index].Message);
        }

        Assert.IsNull(logger.Entries[start].Exception);
        Assert.AreSame(Failure, logger.Entries[start + 1].Exception);
        Assert.IsNull(logger.Entries[start + 2].Exception);
        Assert.AreSame(eventId, logger.Entries[start + 2].EventId);
        Assert.AreSame(Failure, logger.Entries[start + 3].Exception);
        Assert.AreSame(eventId, logger.Entries[start + 3].EventId);
    }
}
