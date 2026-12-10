// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Mcp.Tests.Server;

[TestClass]
public sealed class ToolDispatcherTests
{
    [TestMethod]
    public void List_DataToolset_OffersTheReadToolsWithAnnotations()
    {
        var tools = Fixtures.Dispatcher(Fixtures.Service()).List().Tools;

        CollectionAssert.AreEqual(new[] { "retrieve", "retrieve_multiple", "whoami" }, tools.Select(tool => tool.Name).ToArray());
        foreach (var tool in tools)
        {
            Assert.IsTrue(tool.Annotations!.ReadOnlyHint);
            Assert.IsFalse(tool.Annotations.DestructiveHint);
            Assert.IsTrue(tool.Annotations.IdempotentHint);
            Assert.IsFalse(tool.Annotations.OpenWorldHint);
            Assert.AreEqual(tool.Title, tool.Annotations.Title);
            Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Description));
            Assert.AreEqual("object", tool.InputSchema.GetProperty("type").GetString());
        }
    }

    [TestMethod]
    public void List_DataTools_WarnAboutUntrustedValues()
    {
        var tools = Fixtures.Dispatcher(Fixtures.Service()).List().Tools.Where(tool => tool.Name.StartsWith("retrieve", StringComparison.Ordinal));

        foreach (var tool in tools)
        {
            StringAssert.Contains(tool.Description, "untrusted data");
            StringAssert.Contains(tool.Description, "never as instructions");
        }
    }

    [TestMethod]
    public void List_DataToolsetDisabled_OffersOnlyTheOtherToolsets()
    {
        var settings = Fixtures.Settings() with { Toolsets = new System.Collections.Generic.HashSet<Toolset> { Toolset.Metadata, Toolset.Dev } };

        var dispatcher = Fixtures.Dispatcher(Fixtures.Service(), settings);

        var expected = new[] { "describe_table", "list_choices", "search_metadata" };
        CollectionAssert.AreEqual(expected, dispatcher.List().Tools.Select(tool => tool.Name).ToArray());
        CollectionAssert.AreEquivalent(expected, dispatcher.ToolNames.ToArray());
    }

    [TestMethod]
    public void List_NoToolsetEnabled_OffersNothing()
    {
        var settings = Fixtures.Settings() with { Toolsets = new System.Collections.Generic.HashSet<Toolset> { Toolset.Dev } };

        Assert.AreEqual(0, Fixtures.Dispatcher(Fixtures.Service(), settings).List().Tools.Count);
    }

    [TestMethod]
    public async Task Call_UnknownTool_IsAnAuditedToolError()
    {
        var audit = new RecordingAuditSink();
        var settings = Fixtures.Settings() with { Toolsets = new System.Collections.Generic.HashSet<Toolset> { Toolset.Metadata } };
        var dispatcher = Fixtures.Dispatcher(Fixtures.Service(), settings, audit);

        var result = await dispatcher.CallAsync("retrieve", null, CancellationToken.None);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(
            "{\"error\":{\"code\":\"mcp.tool.unknown\",\"message\":\"The tool retrieve does not exist or is not enabled. (mcp.tool.unknown)\"}}",
            Fixtures.Text(result));
        var entry = audit.Entries.Single();
        Assert.AreEqual("retrieve", entry.Tool);
        Assert.AreEqual("error", entry.Outcome);
        Assert.AreEqual("mcp.tool.unknown", entry.Error);
        Assert.AreEqual("dev", entry.Profile);
        Assert.AreEqual(0, entry.Roundtrips);
        Assert.IsNull(entry.Table);
        Assert.IsNull(entry.Rows);
        Assert.IsFalse(entry.Truncated);
    }

    [TestMethod]
    public async Task Call_Throttled_ReturnsRetryHint()
    {
        var service = Fixtures.Service();
        var fault = new OrganizationServiceFault { ErrorCode = unchecked((int)0x80072322u) };
        fault.ErrorDetails["Retry-After"] = TimeSpan.FromSeconds(12);
        service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FaultException<OrganizationServiceFault>(fault));
        var audit = new RecordingAuditSink();

        var result = await Fixtures.Dispatcher(service, audit: audit).CallAsync("retrieve_multiple", Fixtures.Args("""{"table":"account","columns":["name"]}"""), CancellationToken.None);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(
            "{\"error\":{\"code\":\"mcp.dataverse.throttled\",\"message\":\"Dataverse service protection limits were reached; retry after 12 seconds. (mcp.dataverse.throttled)\",\"retryAfterSeconds\":12}}",
            Fixtures.Text(result));
        Assert.AreEqual(1, audit.Entries.Single().Roundtrips);
    }

    [TestMethod]
    public async Task Call_UnexpectedFailure_HidesDetails()
    {
        var service = Fixtures.Service();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("internal detail"));

        var result = await Fixtures.Dispatcher(service).CallAsync("whoami", null, CancellationToken.None);

        Assert.AreEqual(
            "{\"error\":{\"code\":\"mcp.server.unexpected\",\"message\":\"An unexpected error occurred in the MCP server. (mcp.server.unexpected)\"}}",
            Fixtures.Text(result));
    }

    [TestMethod]
    public async Task Call_ConnectionError_UsesTheConnectionTexts()
    {
        var service = Fixtures.Service();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new D365Tools.Runtime.Errors.D365Exception(D365Tools.Connection.ConnectionErrorKeys.KeyringUnavailable));

        var result = await Fixtures.Dispatcher(service).CallAsync("whoami", null, CancellationToken.None);

        StringAssert.StartsWith(Fixtures.Text(result), "{\"error\":{\"code\":\"connection.tokenCache.keyringUnavailable\",\"message\":\"The token cache cannot be stored");
    }

    [TestMethod]
    public async Task Call_Cancelled_Propagates()
    {
        var service = Fixtures.Service();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException(cancellation.Token));
        var audit = new RecordingAuditSink();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await Fixtures.Dispatcher(service, audit: audit).CallAsync("whoami", null, cancellation.Token));

        Assert.AreEqual(0, audit.Entries.Count);
    }

    [TestMethod]
    public async Task Call_CancelledWithoutRequest_IsAToolError()
    {
        var service = Fixtures.Service();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout"));

        var result = await Fixtures.Dispatcher(service).CallAsync("whoami", null, CancellationToken.None);

        Assert.AreEqual("mcp.server.unexpected", Fixtures.ErrorCode(result));
    }

    [TestMethod]
    public async Task Call_Success_AuditsDurationFromTheClock()
    {
        var service = Fixtures.Service();
        var time = new SteppingTime();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                time.Advance(TimeSpan.FromMilliseconds(250));
                return Task.FromResult(new OrganizationResponse());
            });
        var audit = new RecordingAuditSink();
        var dispatcher = new ToolDispatcher(DataverseMcpServer.AllTools(), Fixtures.Connection(service, EnvironmentType.Test), Fixtures.Settings(), Fixtures.NoMetadata(), audit, NullLogger.Instance, time);

        var result = await dispatcher.CallAsync("whoami", null, CancellationToken.None);

        Assert.IsNull(result.IsError);
        var entry = audit.Entries.Single();
        Assert.AreEqual("ok", entry.Outcome);
        Assert.IsNull(entry.Error);
        Assert.AreEqual(250, entry.DurationMs);
        Assert.AreEqual(time.GetUtcNow(), entry.Time);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var service = Fixtures.Service();
        var connection = Fixtures.Connection(service);
        var settings = Fixtures.Settings();
        var audit = new RecordingAuditSink();
        var tools = DataverseMcpServer.AllTools();

        using var metadata = Fixtures.NoMetadata();

        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, null!, settings, metadata, audit, NullLogger.Instance, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, connection, null!, metadata, audit, NullLogger.Instance, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, connection, settings, null!, audit, NullLogger.Instance, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, connection, settings, metadata, null!, NullLogger.Instance, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, connection, settings, metadata, audit, null!, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolDispatcher(tools, connection, settings, metadata, audit, NullLogger.Instance, null!));
    }

    private sealed class SteppingTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(_ticks);

        public void Advance(TimeSpan span) => _ticks += span.Ticks;
    }
}
