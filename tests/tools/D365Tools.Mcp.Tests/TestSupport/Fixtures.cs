// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Writes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.TestSupport;

/// <summary>Invented test data and a dispatcher over a substituted organization service.</summary>
internal static class Fixtures
{
    /// <summary>Settings for tests; query validation is off unless a test asks for it.</summary>
    public static McpSettings Settings(int rowLimit = McpSettings.DefaultRowLimit, int budget = McpSettings.DefaultResponseBudget, bool validate = false) =>
        new() { ProfileName = "dev", RowLimit = rowLimit, ResponseBudget = budget, ValidateQueries = validate };

    /// <summary>The hand-made metadata snapshot shared with the generator tests.</summary>
    public static string SnapshotFolder => Path.Combine(RepositoryRoot(), "tests", "fixtures", "metadata");

    /// <summary>A metadata cache over the fixture snapshot.</summary>
    public static MetadataCache SnapshotMetadata(TimeProvider? time = null) =>
        new(new SnapshotMetadataSource(SnapshotFolder), TimeSpan.FromMinutes(15), time ?? TimeProvider.System);

    /// <summary>A metadata cache whose source must not be used.</summary>
    public static MetadataCache NoMetadata() =>
        new(Substitute.For<IMetadataSource>(), TimeSpan.Zero, TimeProvider.System);

    public static IOrganizationServiceAsync2 Service() => Substitute.For<IOrganizationServiceAsync2>();

    public static DataverseConnection Connection(IOrganizationServiceAsync2 service, EnvironmentType type = EnvironmentType.Dev, bool canWrite = false) =>
        new("dev", new ConnectionCapabilities(type, canWrite), service);

    public static Dictionary<string, JsonElement> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    public static Entity Account(int index)
    {
        var account = new Entity("account", Guid.Parse($"00000000-0000-0000-0000-{index:D12}"));
        account["name"] = "Account " + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        account["revenue"] = new Money(1000m + index);
        return account;
    }

    public static EntityCollection Page(IEnumerable<Entity> entities, bool more = false, string? cookie = null) =>
        new([.. entities]) { MoreRecords = more, PagingCookie = cookie };

    /// <summary>Makes the service return the pages in order and records the FetchXML of each call.</summary>
    public static List<string> ReturnPages(IOrganizationServiceAsync2 service, params EntityCollection[] pages)
    {
        var queries = new List<string>();
        var index = 0;
        service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                queries.Add(((FetchExpression)call.Arg<QueryBase>()).Query);
                return Task.FromResult(pages[Math.Min(index++, pages.Length - 1)]);
            });
        return queries;
    }

    public static ToolDispatcher Dispatcher(
        IOrganizationServiceAsync2 service,
        McpSettings? settings = null,
        RecordingAuditSink? audit = null,
        MetadataCache? metadata = null,
        DataverseConnection? connection = null,
        WriteSession? writes = null,
        TimeProvider? time = null)
    {
        var resolved = settings ?? Settings();
        return new(
            DataverseMcpServer.AllTools(),
            connection ?? Connection(service),
            resolved,
            metadata ?? SnapshotMetadata(),
            audit ?? new RecordingAuditSink(),
            NullLogger.Instance,
            time ?? TimeProvider.System,
            writes ?? Writes(resolved, time));
    }

    /// <summary>A write session for the environment <c>contoso.example.invalid</c>.</summary>
    public static WriteSession Writes(McpSettings? settings = null, TimeProvider? time = null) =>
        new(settings ?? Settings(), "contoso.example.invalid", time ?? TimeProvider.System);

    /// <summary>Settings with every toolset, the given budget and query validation.</summary>
    public static McpSettings AllToolsets(int budget = McpSettings.DefaultResponseBudget) =>
        Settings(budget: budget, validate: true) with { Toolsets = new HashSet<Toolset> { Toolset.Data, Toolset.Metadata, Toolset.Dev } };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Dynamics365Tools.slnx")))
        {
            directory = directory.Parent!;
        }

        return directory.FullName;
    }

    public static string Text(CallToolResult result) => ((TextContentBlock)result.Content.Single()).Text;

    public static JsonObject Json(CallToolResult result) => JsonNode.Parse(Text(result))!.AsObject();

    public static string ErrorCode(CallToolResult result) => Json(result)["error"]!["code"]!.GetValue<string>();
}

/// <summary>Collects audit entries.</summary>
internal sealed class RecordingAuditSink : IAuditSink
{
    private readonly List<AuditEntry> _entries = [];

    public IReadOnlyList<AuditEntry> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public void Write(AuditEntry entry)
    {
        lock (_entries)
        {
            _entries.Add(entry);
        }
    }
}
