// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tools;

/// <summary><c>retrieve</c>: one record by id with explicit columns; one roundtrip.</summary>
internal sealed class RetrieveTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("retrieve", Toolset.Data, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var table = arguments.RequiredString("table");
        var id = arguments.RequiredGuid("id");
        var columns = arguments.RequiredStrings("columns").Distinct().ToList();
        var formatted = arguments.Flag("formattedValues");
        context.Settings.Access.EnsureTable(table);
        foreach (var column in columns)
        {
            context.Settings.Access.EnsureColumn(table, column);
        }

        if (context.Settings.ValidateQueries)
        {
            var validator = await MetadataLookup.ValidatorAsync(context, cancellationToken);
            var known = validator.Table(table);
            foreach (var column in columns)
            {
                validator.Column(known, column);
            }
        }

        var entity = await context.Reader.RetrieveAsync(table, id, new ColumnSet([.. columns]), cancellationToken);
        var record = context.Formatter.Format(entity, columns, formatted);
        var payload = new JsonObject { ["table"] = table, ["record"] = record.Record };
        if (record.Truncated)
        {
            payload["truncated"] = true;
        }

        return new ToolResult(payload, table, 1, record.Truncated);
    }
}
