// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Msal;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Hosting;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Hosting;

[TestClass]
public sealed class HostingSupportTests
{
    [TestMethod]
    public void Logger_WritesRedactedLinesAtOrAboveTheMinimum()
    {
        using var writer = new StringWriter();
        using var factory = new TextWriterLoggerFactory(writer, LogLevel.Warning);
        var logger = factory.CreateLogger("test");

        logger.LogInformation("hidden");
        logger.LogWarning("client_secret=abc");
        logger.LogError(new InvalidOperationException("password=xyz"), "failed");
        factory.AddProvider(null!);

        Assert.AreEqual(
            "warning test: client_secret=[redacted]" + Environment.NewLine
            + "error test: failed | System.InvalidOperationException: password=[redacted]" + Environment.NewLine,
            writer.ToString());
        Assert.IsTrue(logger.IsEnabled(LogLevel.Critical));
        Assert.IsFalse(logger.IsEnabled(LogLevel.Information));
        Assert.IsNull(logger.BeginScope("scope"));
    }

    [TestMethod]
    public async Task Writers_FlushEveryLine()
    {
        using var logWriter = new FlushCountingWriter();
        using var auditWriter = new FlushCountingWriter();
        using var promptWriter = new FlushCountingWriter();
        using var factory = new TextWriterLoggerFactory(logWriter, LogLevel.Warning);

        factory.CreateLogger("t").LogWarning("one");
        new JsonLineAuditSink(auditWriter).Write(new AuditEntry(DateTimeOffset.UnixEpoch, "t", "dev", "ok", null, null, null, false, 0, 0));
        await new TextWriterDeviceCodePresenter(promptWriter).PresentAsync(
            new DeviceCodePrompt("C", new Uri("https://example.invalid/"), DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.AreEqual(1, logWriter.Flushes);
        Assert.AreEqual(1, auditWriter.Flushes);
        Assert.AreEqual(1, promptWriter.Flushes);
    }

    [TestMethod]
    public void Logger_NoneIsNeverEnabled()
    {
        using var factory = new TextWriterLoggerFactory(TextWriter.Null, LogLevel.Trace);
        var logger = factory.CreateLogger("test");

        Assert.IsTrue(logger.IsEnabled(LogLevel.Trace));
        Assert.IsFalse(logger.IsEnabled(LogLevel.None));
    }

    [TestMethod]
    public void Logger_Validates()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextWriterLoggerFactory(null!, LogLevel.Warning));
        using var factory = new TextWriterLoggerFactory(TextWriter.Null, LogLevel.Warning);
        Assert.ThrowsExactly<ArgumentNullException>(() => factory.CreateLogger("x").Log(LogLevel.Error, default, "state", null, null!));
    }

    [TestMethod]
    public async Task DeviceCodePresenter_WritesTheEnglishPrompt()
    {
        using var writer = new StringWriter();

        await new TextWriterDeviceCodePresenter(writer).PresentAsync(
            new DeviceCodePrompt("ABC-123", new Uri("https://example.invalid/device"), DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.AreEqual("To sign in to Dataverse, open https://example.invalid/device and enter the code ABC-123." + Environment.NewLine, writer.ToString());
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextWriterDeviceCodePresenter(null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new TextWriterDeviceCodePresenter(writer).PresentAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    public void AuditSink_WritesOneRedactedJsonLinePerEntry()
    {
        using var writer = new StringWriter();
        var sink = new JsonLineAuditSink(writer);

        sink.Write(new AuditEntry(DateTimeOffset.UnixEpoch, "retrieve", "dev", "ok", null, "account", 1, false, 1, 12));
        sink.Write(new AuditEntry(DateTimeOffset.UnixEpoch, "whoami", "dev", "error", "mcp.server.unexpected", null, null, true, 0, 3));

        var lines = writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(
            "{\"audit\":{\"time\":\"1970-01-01T00:00:00+00:00\",\"tool\":\"retrieve\",\"profile\":\"dev\",\"outcome\":\"ok\",\"table\":\"account\",\"rows\":1,\"truncated\":false,\"roundtrips\":1,\"durationMs\":12}}",
            lines[0]);
        sink.Write(new AuditEntry(
            DateTimeOffset.UnixEpoch, "update", "dev", "ok", null, "account", null, false, 1, 5, "update", Guid.Parse("00000000-0000-0000-0000-000000000001"), ["name"], "execute", "token"));
        Assert.AreEqual(
            "{\"audit\":{\"time\":\"1970-01-01T00:00:00+00:00\",\"tool\":\"update\",\"profile\":\"dev\",\"outcome\":\"ok\",\"table\":\"account\",\"truncated\":false,"
            + "\"roundtrips\":1,\"durationMs\":5,\"operation\":\"update\",\"recordId\":\"00000000-0000-0000-0000-000000000001\",\"columns\":[\"name\"],\"stage\":\"execute\",\"confirmation\":\"token\"}}",
            writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)[2]);
        Assert.AreEqual(
            "{\"audit\":{\"time\":\"1970-01-01T00:00:00+00:00\",\"tool\":\"whoami\",\"profile\":\"dev\",\"outcome\":\"error\",\"error\":\"mcp.server.unexpected\",\"truncated\":true,\"roundtrips\":0,\"durationMs\":3}}",
            lines[1]);
    }

    [TestMethod]
    public void AuditSink_RedactsSecrets()
    {
        using var writer = new StringWriter();

        new JsonLineAuditSink(writer).Write(new AuditEntry(DateTimeOffset.UnixEpoch, "t", "secret=abc", "ok", null, null, null, false, 0, 0));

        Assert.IsFalse(writer.ToString().Contains("abc", StringComparison.Ordinal));
        Assert.ThrowsExactly<ArgumentNullException>(() => new JsonLineAuditSink(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new JsonLineAuditSink(writer).Write(null!));
    }

    [TestMethod]
    public void Messages_FormatWithKey()
    {
        Assert.AreEqual(
            "The table email is blocked by the server's access policy. (mcp.access.tableDenied)",
            EnglishMessages.Default.Format(new D365Error(McpErrorKeys.TableDenied, new TranslationArgument("table", "email"))));
        Assert.AreEqual(
            "No connection profile named x exists. (connection.profile.notFound)",
            EnglishMessages.Default.Format(new D365Error(D365Tools.Connection.ConnectionErrorKeys.ProfileNotFound, new TranslationArgument("name", "x"))));
    }

    [TestMethod]
    public void Messages_MissingResource_Throws()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => EnglishMessages.Load(typeof(EnglishMessages).Assembly, "missing.json"));

        Assert.AreEqual("missing.json", exception.Message);
    }

    [TestMethod]
    public void Keys_AllHaveEnglishText_AndNoTextIsUnused()
    {
        var keys = new[] { typeof(McpErrorKeys), typeof(McpTextKeys) }
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Select(field => ((TranslationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var texts = EnglishMessages.Load(typeof(EnglishMessages).Assembly, "D365Tools.Mcp.i18n.en.json")
            .Select(entry => entry.Key.Value)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(keys, texts);
    }

    [TestMethod]
    public void Keys_AllEnglishTextsAreNonEmpty()
    {
        foreach (var entry in EnglishMessages.Load(typeof(EnglishMessages).Assembly, "D365Tools.Mcp.i18n.en.json"))
        {
            Assert.AreEqual("en", entry.Language);
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Template), entry.Key.Value);
        }
    }

    [TestMethod]
    public void ToolDefinitions_AreValidJsonSchemas()
    {
        foreach (var name in new[]
        {
            "retrieve", "retrieve_multiple", "whoami", "create", "update", "delete", "associate", "disassociate", "list_solutions",
            "plugin_trace_tail", "describe_labels", "ribbon_export", "ribbon_import", "set_labels", "set_external_values",
            "list_views", "describe_view", "create_view", "update_view", "delete_view", "set_default_view",
            "list_forms", "describe_form", "update_form", "capture_screenshot",
        })
        {
            using var stream = typeof(EnglishMessages).Assembly.GetManifestResourceStream("D365Tools.Mcp.Tools.Definitions." + name + ".json")!;
            using var document = JsonDocument.Parse(stream);
            Assert.AreEqual(name, document.RootElement.GetProperty("name").GetString());
            Assert.IsFalse(document.RootElement.GetProperty("inputSchema").GetProperty("additionalProperties").GetBoolean());
        }
    }

    [TestMethod]
    public void CompactOperators_MatchTheSchemaEnum()
    {
        using var stream = typeof(EnglishMessages).Assembly.GetManifestResourceStream("D365Tools.Mcp.Tools.Definitions.retrieve_multiple.json")!;
        using var document = JsonDocument.Parse(stream);
        var schemaOperators = document.RootElement.GetProperty("inputSchema").GetProperty("properties").GetProperty("filter")
            .GetProperty("items").GetProperty("properties").GetProperty("operator").GetProperty("enum")
            .EnumerateArray().Select(item => item.GetString()!).ToList();

        CollectionAssert.AreEquivalent(D365Tools.Mcp.Queries.CompactQuery.OperatorNames.ToList(), schemaOperators);
    }

    [TestMethod]
    public void AuditEntry_HasNoValueFields()
    {
        var names = typeof(AuditEntry).GetProperties().Select(property => property.Name).ToList();

        CollectionAssert.AreEquivalent(
            new List<string> { "Time", "Tool", "Profile", "Outcome", "Error", "Table", "Rows", "Truncated", "Roundtrips", "DurationMs", "Operation", "RecordId", "Columns", "Stage", "Confirmation", "Caller" },
            names);
    }
}
