// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Mcp.Configuration;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>plugin_trace_tail</c>: the newest plug-in trace log rows, optionally filtered by type name (contains),
/// correlation id and a start time; one roundtrip. The trace table must be allowed by the access policy; denied
/// columns are left out. Rows are cut to the row limit and the response budget, long texts to 2000 characters.
/// </summary>
internal sealed class PluginTraceTailTool : IMcpTool
{
    /// <summary>The number of rows when <c>top</c> is not given.</summary>
    public const int DefaultTop = 10;

    private const string Table = "plugintracelog";
    private const string CreatedOn = "createdon";

    private static readonly string[] Columns =
    [
        CreatedOn, "typename", "messagename", "primaryentity", "mode", "depth", "correlationid", "performanceexecutionduration",
        "exceptiondetails", "messageblock",
    ];

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("plugin_trace_tail", Toolset.Dev, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var access = context.Settings.Access;
        access.EnsureTable(Table);
        var columns = Columns.Where(column => !access.IsColumnDenied(Table, column)).ToList();
        var top = Math.Min(arguments.OptionalPositiveInt("top") ?? DefaultTop, context.Settings.RowLimit);
        var entity = new XElement(
            "entity",
            new XAttribute("name", Table),
            DevQuery.Attributes(columns),
            Filter(arguments),
            new XElement("order", new XAttribute("attribute", CreatedOn), new XAttribute("descending", "true")));
        var page = await context.Reader.RetrieveMultipleAsync(DevQuery.Fetch(entity, top), cancellationToken);
        var formatted = page.Entities.Select(trace => context.Formatter.Format(trace, columns, false)).ToList();
        var rows = formatted.Select(record => (JsonNode)record.Record).ToList();
        var truncated = page.MoreRecords || formatted.Any(record => record.Truncated);
        return DevQuery.Shape("traces", rows, truncated, context.Settings.ResponseBudget, Table);
    }

    // An empty filter is left out of the query.
    private static XElement? Filter(ToolArguments arguments)
    {
        var filter = new XElement("filter");
        if (arguments.OptionalString("typeName") is { } typeName)
        {
            filter.Add(DevQuery.Condition("typename", "like", "%" + typeName + "%"));
        }

        if (arguments.Has("correlationId"))
        {
            filter.Add(DevQuery.Condition("correlationid", "eq", arguments.RequiredGuid("correlationId").ToString()));
        }

        if (arguments.OptionalString("since") is { } since)
        {
            filter.Add(DevQuery.Condition(CreatedOn, "ge", Since(since)));
        }

        return filter.HasElements ? filter : null;
    }

    private static string Since(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var since)
            ? since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            : throw ToolArguments.Invalid("since");
}
