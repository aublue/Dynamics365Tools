// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Queries;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>retrieve_multiple</c>: a compact JSON query or FetchXML, checked by the access policy, limited by the row
/// limit and the response budget, one roundtrip per call. The cursor continues with the next Dataverse page, or
/// inside the same page when the budget cut it.
/// </summary>
internal sealed class RetrieveMultipleTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("retrieve_multiple", Toolset.Data, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var settings = context.Settings;
        var query = FetchQuery.Parse(QueryText(arguments), settings.Access);
        if (settings.ValidateQueries)
        {
            (await MetadataLookup.ValidatorAsync(context, cancellationToken)).Validate(query.Definition);
        }

        var cursor = arguments.OptionalString("cursor") is { } text ? PagingCursor.Decode(text, settings.RowLimit) : null;
        var (fetchXml, pageSize) = query.Render(settings.RowLimit, cursor);
        var page = await context.Reader.RetrieveMultipleAsync(new FetchExpression(fetchXml), cancellationToken);

        var formattedValues = arguments.Flag("formattedValues");
        var position = cursor is null ? new PagePosition(1, null, 0, pageSize) : new PagePosition(cursor.Page, cursor.Cookie, cursor.Skip, pageSize);
        var formatted = page.Entities.Skip(position.Skip).Select(entity => context.Formatter.Format(entity, null, formattedValues)).ToList();
        var next = !query.HasTop && page.MoreRecords ? new PagingCursor(position.Page + 1, page.PagingCookie, 0, pageSize) : null;
        return Shape(query.Table, formatted, position, next, new ResponseBudget(settings.ResponseBudget));
    }

    private static string QueryText(ToolArguments arguments)
    {
        var fetchXml = arguments.OptionalString("fetchXml");
        if ((fetchXml is null) == !arguments.Has("table"))
        {
            throw new D365Exception(McpErrorKeys.QuerySourceAmbiguous);
        }

        return fetchXml ?? CompactQuery.ToFetchXml(arguments);
    }

    private static ToolResult Shape(
        string table,
        List<FormattedRecord> formatted,
        PagePosition position,
        PagingCursor? next,
        ResponseBudget budget)
    {
        // Records that fit on their own, then fewer until the whole response (with its cursor) fits.
        var taken = budget.Fit([.. formatted.Select(record => (JsonNode)record.Record)], 0);
        var shaped = Build(table, formatted, position, next, taken);
        while (!budget.Allows(McpJson.Text(shaped.Payload).Length) && taken > 1)
        {
            taken--;
            shaped = Build(table, formatted, position, next, taken);
        }

        return shaped;
    }

    private static ToolResult Build(string table, List<FormattedRecord> formatted, PagePosition position, PagingCursor? next, int taken)
    {
        var budgetCut = taken < formatted.Count;
        var cursor = budgetCut ? new PagingCursor(position.Page, position.Cookie, position.Skip + taken, position.PageSize) : next;
        var truncated = budgetCut || formatted.Take(taken).Any(record => record.Truncated);
        var payload = Envelope(table, [.. formatted.Take(taken).Select(record => record.Record.DeepClone())], cursor, truncated);
        return new ToolResult(payload, table, taken, truncated);
    }

    private static JsonObject Envelope(string table, JsonArray records, PagingCursor? cursor, bool truncated)
    {
        var envelope = new JsonObject { ["table"] = table, ["records"] = records };
        if (cursor is not null)
        {
            envelope["cursor"] = cursor.Encode();
        }

        if (truncated)
        {
            envelope["truncated"] = true;
        }

        return envelope;
    }

    private sealed record PagePosition(int Page, string? Cookie, int Skip, int PageSize);
}
