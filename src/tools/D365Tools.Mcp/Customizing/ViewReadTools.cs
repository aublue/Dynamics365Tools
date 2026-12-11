// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// <c>list_views</c>: the system views of a table with id, name, query type, default and quick find flags, state and
/// whether they are managed, customizable and deletable. One query (plus metadata on a cold cache).
/// </summary>
internal sealed class ListViewsTool : IMcpTool
{
    private const string QueryTypeArgument = "queryType";

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("list_views", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (table, _) = await MetadataLookup.TableAsync(context, arguments.RequiredString(CustomizingSupport.TableArgument), cancellationToken);
        var query = new QueryExpression(ViewRecord.Entity) { ColumnSet = new ColumnSet(ViewRecord.SummaryColumns) };
        query.Criteria.AddCondition(ViewRecord.TableColumn, ConditionOperator.Equal, await ViewSupport.TypeCodeAsync(context, table.Name, cancellationToken));
        if (arguments.OptionalString(QueryTypeArgument) is { } name)
        {
            query.Criteria.AddCondition(ViewRecord.QueryTypeColumn, ConditionOperator.Equal, ViewQueryTypes.Code(name) ?? throw ToolArguments.Invalid(QueryTypeArgument));
        }

        query.AddOrder(ViewRecord.QueryTypeColumn, OrderType.Ascending);
        query.AddOrder(ViewRecord.NameColumn, OrderType.Ascending);
        var rows = await context.Reader.RetrieveMultipleAsync(query, cancellationToken);
        var items = rows.Entities.Select(row => (JsonNode)ViewRecord.From(row, withQuery: false).Summary()).ToList();
        var (shaped, taken) = CustomizingSupport.Shape(new JsonObject { ["table"] = table.Name }, "views", items, context.Settings.ResponseBudget);
        return new ToolResult(shaped, table.Name, taken, taken < items.Count);
    }
}

/// <summary>
/// <c>describe_view</c>: one system view as a structured model (grid settings, columns with widths, sort, filter
/// with nested filters, linked tables), its name and description in every language, and the raw FetchXML and layout.
/// Three roundtrips: the view and the labels of name and description.
/// </summary>
internal sealed class DescribeViewTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("describe_view", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var view = await ViewRecord.ReadAsync(context, arguments.RequiredGuid(ViewSupport.ViewArgument), cancellationToken);
        var payload = view.Summary();
        payload["table"] = view.Table;
        if (!string.IsNullOrEmpty(view.Description))
        {
            payload["description"] = view.Description;
        }

        payload["labels"] = new JsonObject
        {
            ["name"] = CustomizingSupport.Texts(await ViewSupport.LabelsAsync(context, view.Id, ViewRecord.NameColumn, cancellationToken)),
            ["description"] = CustomizingSupport.Texts(await ViewSupport.LabelsAsync(context, view.Id, ViewRecord.DescriptionColumn, cancellationToken)),
        };
        foreach (var (key, value) in ViewSupport.Shape(view.Query))
        {
            payload[key] = value?.DeepClone();
        }

        payload["fetchXml"] = view.Query.FetchXml;
        payload["layoutXml"] = view.Query.LayoutXml;
        var length = McpJson.Text(payload).Length;
        return new ResponseBudget(context.Settings.ResponseBudget).Allows(length)
            ? new ToolResult(payload, view.Table)
            : throw new D365Exception(McpErrorKeys.CustomizingResponseTooLarge, new TranslationArgument("length", length), new TranslationArgument("budget", context.Settings.ResponseBudget));
    }
}
