// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Tools;

/// <summary>
/// <c>list_choices</c>: the values and labels of a choice column (<c>table</c> and <c>column</c>) or of a global
/// choice (<c>optionSet</c>). Served from the metadata cache.
/// </summary>
internal sealed class ListChoicesTool : IMcpTool
{
    private static readonly HashSet<string> ChoiceTypes = ["picklist", "state", "status", "multiSelect"];

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("list_choices", Toolset.Metadata, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var optionSet = arguments.OptionalString("optionSet");
        if (optionSet is not null && arguments.Has("table"))
        {
            throw ToolArguments.Invalid("optionSet");
        }

        var (payload, options) = optionSet is null
            ? await ForColumnAsync(arguments, context, cancellationToken)
            : await ForChoiceSetAsync(optionSet, context, cancellationToken);
        var items = options.Select(option => (JsonNode)SchemaFormatter.Option(option)).ToList();
        var (shaped, taken) = new ResponseBudget(context.Settings.ResponseBudget).Shape(items, count => Envelope(payload, items, count), 0);
        return new ToolResult(shaped, payload["table"]?.GetValue<string>(), taken, taken < items.Count);
    }

    private static async Task<(JsonObject Payload, IReadOnlyList<ChoiceOption> Options)> ForColumnAsync(
        ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (table, validator) = await MetadataLookup.TableAsync(context, arguments.RequiredString("table"), cancellationToken);
        var name = arguments.RequiredString("column");
        context.Settings.Access.EnsureColumn(table.Name, name);
        var column = validator.Column(table, name);
        if (!ChoiceTypes.Contains(column.Type))
        {
            throw new D365Exception(McpErrorKeys.NotAChoice, new TranslationArgument("table", table.Name), new TranslationArgument("column", column.Name));
        }

        var payload = new JsonObject { ["table"] = table.Name, ["column"] = column.Name };
        if (column.OptionSet is not null)
        {
            payload["optionSet"] = column.OptionSet;
        }

        var options = column.Options ?? (column.OptionSet is { } global ? (await ChoiceSetAsync(global, context, cancellationToken)).Options : []);
        return (payload, options);
    }

    private static async Task<(JsonObject Payload, IReadOnlyList<ChoiceOption> Options)> ForChoiceSetAsync(
        string name, ToolContext context, CancellationToken cancellationToken)
    {
        var choiceSet = await ChoiceSetAsync(name, context, cancellationToken);
        var payload = new JsonObject { ["optionSet"] = choiceSet.Name };
        if (choiceSet.DisplayName is not null)
        {
            payload["displayName"] = choiceSet.DisplayName;
        }

        return (payload, choiceSet.Options);
    }

    private static async Task<ChoiceSetInfo> ChoiceSetAsync(string name, ToolContext context, CancellationToken cancellationToken) =>
        await context.Metadata.GetChoiceSetAsync(context.Reader, name, cancellationToken)
            ?? throw new D365Exception(McpErrorKeys.ChoiceSetUnknown, new TranslationArgument("name", name));

    private static JsonObject Envelope(JsonObject payload, List<JsonNode> items, int count)
    {
        var shaped = (JsonObject)payload.DeepClone();
        shaped["options"] = new JsonArray([.. items.Take(count).Select(item => item.DeepClone())]);
        if (count < items.Count)
        {
            shaped["truncated"] = true;
        }

        return shaped;
    }
}
