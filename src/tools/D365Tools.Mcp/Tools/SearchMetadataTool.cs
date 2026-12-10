// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>search_metadata</c>: fuzzy search over logical and display names of tables and columns, best matches first
/// with a score from 0 to 1. Works on the cached index only; tables and columns the access policy blocks are never
/// returned.
/// </summary>
internal sealed class SearchMetadataTool : IMcpTool
{
    /// <summary>Matches returned when <c>top</c> is not given.</summary>
    public const int DefaultTop = 10;

    /// <summary>The most matches a call returns.</summary>
    public const int MaxTop = 50;

    /// <summary>Matches scoring below this are dropped.</summary>
    public const double MinimumScore = 0.5;

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("search_metadata", Toolset.Metadata, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var term = arguments.RequiredString("query");
        var top = Math.Min(arguments.OptionalPositiveInt("top") ?? DefaultTop, MaxTop);
        var table = arguments.OptionalString("table");
        var access = context.Settings.Access;
        var index = await context.Metadata.GetIndexAsync(context.Reader, cancellationToken);
        var candidates = table is null ? Everything(term, index, access) : InTable(term, table, index, access);
        var matches = candidates
            .Where(match => match.Score >= MinimumScore)
            .OrderByDescending(match => match.Score)
            .ThenBy(match => match.Table, StringComparer.Ordinal)
            .ThenBy(match => match.Column, StringComparer.Ordinal)
            .Take(top)
            .Select(match => (JsonNode)match.ToJson())
            .ToList();
        var (payload, taken) = new ResponseBudget(context.Settings.ResponseBudget).Shape(matches, count => Envelope(matches, count), 0);
        return new ToolResult(payload, table, taken, taken < matches.Count);
    }

    private static JsonObject Envelope(List<JsonNode> matches, int count)
    {
        var payload = new JsonObject { ["results"] = new JsonArray([.. matches.Take(count).Select(match => match.DeepClone())]) };
        if (count < matches.Count)
        {
            payload["truncated"] = true;
        }

        return payload;
    }

    private static IEnumerable<Match> Everything(string term, MetadataIndex index, AccessPolicy access)
    {
        var tables = index.Tables.Where(entry => access.IsTableAllowed(entry.Name)).ToList();
        return tables.Select(entry => TableMatch(term, entry)).Concat(tables.SelectMany(entry => ColumnMatches(term, entry, access)));
    }

    private static IEnumerable<Match> InTable(string term, string table, MetadataIndex index, AccessPolicy access)
    {
        access.EnsureTable(table);
        return ColumnMatches(term, new QueryValidator(index, access).Table(table), access);
    }

    private static Match TableMatch(string term, TableInfo table) =>
        new(Best(term, table.Name, table.DisplayName), table.Name, null, table.DisplayName, null);

    private static IEnumerable<Match> ColumnMatches(string term, TableInfo table, AccessPolicy access) =>
        table.Columns
            .Where(column => !access.IsColumnDenied(table.Name, column.Name))
            .Select(column => new Match(Best(term, column.Name, column.DisplayName), table.Name, column.Name, column.DisplayName, column.Type));

    private static double Best(string term, string name, string? displayName) =>
        Math.Round(Math.Max(NameMatcher.Score(term, name), NameMatcher.Score(term, displayName)), 2);

    private sealed record Match(double Score, string Table, string? Column, string? DisplayName, string? Type)
    {
        public JsonObject ToJson()
        {
            var entry = new JsonObject { ["table"] = Table };
            AddIfSet(entry, "column", Column);
            AddIfSet(entry, "displayName", DisplayName);
            AddIfSet(entry, "type", Type);
            entry["score"] = Score;
            return entry;
        }

        private static void AddIfSet(JsonObject entry, string name, string? value)
        {
            if (value is not null)
            {
                entry[name] = value;
            }
        }
    }
}
