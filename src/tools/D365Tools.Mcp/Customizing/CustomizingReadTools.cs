// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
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
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// <c>describe_labels</c>: the display name and description of a column in every language, and for choices the
/// options with their labels, descriptions and external values; or the options of a global choice. Also lists the
/// provisioned languages. Two or three roundtrips (languages, column, its options), plus metadata on a cold cache.
/// </summary>
internal sealed class DescribeLabelsTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("describe_labels", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var payload = new JsonObject();
        IReadOnlyList<OptionMetadata> options;
        if (arguments.OptionalString(CustomizingSupport.OptionSetArgument) is null)
        {
            var (table, column, definition) = await CustomizingSupport.ColumnAsync(
                context, arguments.RequiredString(CustomizingSupport.TableArgument), arguments.RequiredString(CustomizingSupport.ColumnArgument), cancellationToken);
            payload["table"] = table;
            payload["column"] = column.Name;
            payload["displayName"] = CustomizingSupport.Texts(definition.DisplayName);
            payload["description"] = CustomizingSupport.Texts(definition.Description);
            var optionSet = (definition as EnumAttributeMetadata)?.OptionSet;
            AddGlobal(payload, optionSet);
            options = [.. optionSet?.Options ?? []];
        }
        else
        {
            var choice = await CustomizingSupport.ChoiceAsync(arguments, context, cancellationToken);
            payload[CustomizingSupport.OptionSetArgument] = choice.Global;
            options = choice.Options;
        }

        payload["languages"] = new JsonArray([.. (await CustomizingSupport.LanguagesAsync(context, cancellationToken)).Select(code => (JsonNode)code)]);
        var items = options.Select(Option).ToList();
        var (shaped, taken) = CustomizingSupport.Shape(payload, "options", items, context.Settings.ResponseBudget);
        return new ToolResult(shaped, (string?)payload["table"], taken, taken < items.Count);
    }

    private static void AddGlobal(JsonObject payload, OptionSetMetadata? optionSet)
    {
        if (optionSet is { IsGlobal: true, Name: { } name })
        {
            payload[CustomizingSupport.OptionSetArgument] = name;
        }
    }

    private static JsonNode Option(OptionMetadata option)
    {
        var entry = new JsonObject { ["value"] = option.Value, ["label"] = CustomizingSupport.Texts(option.Label) };
        if (CustomizingSupport.Texts(option.Description) is { Count: > 0 } description)
        {
            entry["description"] = description;
        }

        if (!string.IsNullOrEmpty(option.ExternalValue))
        {
            entry["externalValue"] = option.ExternalValue;
        }

        return entry;
    }
}

/// <summary>
/// <c>ribbon_export</c>: the <c>RibbonDiffXml</c> of a table as it is in the developer solution (one unmanaged export
/// of that solution), and optionally the command ids of the merged ribbon for reference (one more roundtrip).
/// </summary>
internal sealed class RibbonExportTool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("ribbon_export", Toolset.Customizing, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var (table, _) = await MetadataLookup.TableAsync(context, arguments.RequiredString(CustomizingSupport.TableArgument), cancellationToken);
        var solution = arguments.RequiredString(CustomizingSupport.SolutionArgument);
        var ribbon = (await CustomizingSupport.ExportAsync(context.Reader, solution, cancellationToken)).RibbonOf(table.Name);
        var payload = new JsonObject { ["table"] = table.Name, ["solution"] = solution, ["ribbonDiffXml"] = ribbon };
        var length = McpJson.Text(payload).Length;
        if (!new ResponseBudget(context.Settings.ResponseBudget).Allows(length))
        {
            throw new D365Exception(McpErrorKeys.CustomizingResponseTooLarge, new TranslationArgument("length", length), new TranslationArgument("budget", context.Settings.ResponseBudget));
        }

        if (!arguments.Flag("includeMergedCommands"))
        {
            return new ToolResult(payload, table.Name);
        }

        var merged = await MergedAsync(context, table.Name, cancellationToken);
        var items = merged.Commands.Select(command => (JsonNode)command).ToList();
        var (shaped, taken) = CustomizingSupport.Shape(payload, "mergedCommands", items, context.Settings.ResponseBudget);
        return new ToolResult(shaped, table.Name, taken, taken < items.Count);
    }

    /// <summary>Reads the merged ribbon of a table (all locations).</summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Its command and rule ids.</returns>
    internal static async Task<MergedRibbon> MergedAsync(ToolContext context, string table, CancellationToken cancellationToken)
    {
        var request = new RetrieveEntityRibbonRequest { EntityName = table, RibbonLocationFilter = RibbonLocationFilters.All };
        var response = (RetrieveEntityRibbonResponse)await context.Reader.ExecuteReadAsync(request, cancellationToken);
        return MergedRibbon.Read(response.CompressedEntityXml);
    }
}
