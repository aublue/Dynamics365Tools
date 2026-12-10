// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>describe_table</c>: the compact description of one table (primary columns, entity set, columns with type,
/// required level and lookup targets, keys; optionally choice values and relationships). Served from the metadata
/// cache: at most one index refresh and one table load when the cache is cold, none when it is warm.
/// </summary>
internal sealed class DescribeTableTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("describe_table", Toolset.Metadata, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (table, validator) = await MetadataLookup.TableAsync(context, arguments.RequiredString("table"), cancellationToken);
        var columns = arguments.Has("columns") ? Columns(arguments.RequiredStrings("columns"), table, validator, context) : null;
        var options = new DescribeOptions(columns, arguments.Flag("includeOptions"), arguments.Flag("includeRelationships"));
        var (payload, truncated) = SchemaFormatter.Describe(table, context.Settings.Access, options, new ResponseBudget(context.Settings.ResponseBudget));
        return new ToolResult(payload, table.Name, null, truncated);
    }

    private static HashSet<string> Columns(IEnumerable<string> names, TableInfo table, QueryValidator validator, ToolContext context) =>
        [.. names.Select(name =>
        {
            context.Settings.Access.EnsureColumn(table.Name, name);
            return validator.Column(table, name).Name;
        })];
}
