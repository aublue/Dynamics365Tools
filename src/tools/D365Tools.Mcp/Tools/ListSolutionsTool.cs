// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>list_solutions</c>: the visible solutions with unique name, version, managed flag and publisher unique name,
/// ordered by unique name; one roundtrip, at most the row limit, cut to the response budget.
/// </summary>
internal sealed class ListSolutionsTool : IMcpTool
{
    private const string Solution = "solution";
    private const string Publisher = "publisher";
    private const string PublisherAlias = "publisher";
    private const string UniqueName = "uniquename";
    private const string Version = "version";
    private const string IsManaged = "ismanaged";

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("list_solutions", Toolset.Dev, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var access = context.Settings.Access;
        DevQuery.Ensure(access, Solution, UniqueName, Version, IsManaged);
        DevQuery.Ensure(access, Publisher, UniqueName);
        var filter = new XElement("filter", DevQuery.Condition("isvisible", "eq", "1"));
        if (arguments.OptionalString("name") is { } name)
        {
            filter.Add(DevQuery.Condition(UniqueName, "like", "%" + name + "%"));
        }

        if (arguments.Has("managed"))
        {
            filter.Add(DevQuery.Condition(IsManaged, "eq", arguments.Flag("managed") ? "1" : "0"));
        }

        var entity = new XElement(
            "entity",
            new XAttribute("name", Solution),
            DevQuery.Attributes(UniqueName, Version, IsManaged),
            filter,
            new XElement("order", new XAttribute("attribute", UniqueName)),
            new XElement(
                "link-entity",
                new XAttribute("name", Publisher),
                new XAttribute("from", "publisherid"),
                new XAttribute("to", "publisherid"),
                new XAttribute("link-type", "outer"),
                new XAttribute("alias", PublisherAlias),
                DevQuery.Attributes(UniqueName)));
        var page = await context.Reader.RetrieveMultipleAsync(DevQuery.Fetch(entity, context.Settings.RowLimit), cancellationToken);
        var rows = page.Entities.Select(Row).ToList();
        return DevQuery.Shape("solutions", rows, page.MoreRecords, context.Settings.ResponseBudget, Solution);
    }

    private static JsonNode Row(Entity solution)
    {
        var row = new JsonObject
        {
            ["uniqueName"] = solution.GetAttributeValue<string>(UniqueName),
            ["version"] = solution.GetAttributeValue<string>(Version),
            ["managed"] = solution.GetAttributeValue<bool>(IsManaged),
        };
        if (solution.GetAttributeValue<AliasedValue>(PublisherAlias + "." + UniqueName)?.Value is string publisher)
        {
            row["publisher"] = publisher;
        }

        return row;
    }
}

/// <summary>Shared building blocks of the read-only developer tools: policy checks, FetchXML and response shaping.</summary>
internal static class DevQuery
{
    /// <summary>Throws when the table or one of the columns is blocked.</summary>
    public static void Ensure(AccessPolicy access, string table, params string[] columns)
    {
        access.EnsureTable(table);
        foreach (var column in columns)
        {
            access.EnsureColumn(table, column);
        }
    }

    public static XElement Condition(string column, string fetchOperator, string value) =>
        new("condition", new XAttribute("attribute", column), new XAttribute("operator", fetchOperator), new XAttribute("value", value));

    public static IEnumerable<XElement> Attributes(params IEnumerable<string> columns) =>
        columns.Select(column => new XElement("attribute", new XAttribute("name", column)));

    public static FetchExpression Fetch(XElement entity, int count) =>
        new(new XElement("fetch", new XAttribute("count", count), new XAttribute("page", 1), entity).ToString(SaveOptions.DisableFormatting));

    /// <summary>
    /// Builds <c>{name: [rows], truncated?}</c> within the budget, with at least one row. <c>truncated</c> is set when
    /// rows were left out (by Dataverse or the budget) or a text was shortened.
    /// </summary>
    public static ToolResult Shape(string name, List<JsonNode> rows, bool truncated, int budget, string table)
    {
        var (payload, taken) = new ResponseBudget(budget).Shape(rows, count => Envelope(name, rows, count, truncated), 1);
        return new ToolResult(payload, table, taken, truncated || taken < rows.Count);
    }

    private static JsonObject Envelope(string name, List<JsonNode> rows, int count, bool truncated)
    {
        var payload = new JsonObject { [name] = new JsonArray([.. rows.Take(count).Select(row => row.DeepClone())]) };
        if (truncated || count < rows.Count)
        {
            payload["truncated"] = true;
        }

        return payload;
    }
}
