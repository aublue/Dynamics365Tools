// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Customizing;

/// <summary>A choice column or global choice with its current options, as read for a customizing call.</summary>
/// <param name="Target">The choice.</param>
/// <param name="Options">The options, by value.</param>
/// <param name="Global">The column uses a global choice (or the target is one); option changes then affect every column that uses it.</param>
internal sealed record ChoiceState(ChoiceTarget Target, IReadOnlyList<OptionMetadata> Options, string? Global);

/// <summary>What the customizing tools share: metadata reads, label shapes and the publish and import requests.</summary>
internal static class CustomizingSupport
{
    /// <summary>The argument that names a column's table.</summary>
    public const string TableArgument = "table";

    /// <summary>The argument that names a column.</summary>
    public const string ColumnArgument = "column";

    /// <summary>The argument that names a global choice.</summary>
    public const string OptionSetArgument = "optionSet";

    /// <summary>The argument that names the developer solution.</summary>
    public const string SolutionArgument = "solution";

    private static readonly HashSet<string> ChoiceTypes = ["picklist", "multiSelect"];

    /// <summary>Checks a table and column against the access policy and the metadata, then reads the column definition with all labels.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table logical name.</param>
    /// <param name="column">The column logical name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The checked names and the definition.</returns>
    public static async Task<(string Table, ColumnInfo Column, AttributeMetadata Definition)> ColumnAsync(
        ToolContext context, string table, string column, CancellationToken cancellationToken)
    {
        var (info, validator) = await MetadataLookup.TableAsync(context, table, cancellationToken);
        context.Settings.Access.EnsureColumn(info.Name, column);
        var checkedColumn = validator.Column(info, column);
        var request = new RetrieveAttributeRequest { EntityLogicalName = info.Name, LogicalName = checkedColumn.Name, RetrieveAsIfPublished = true };
        var response = (RetrieveAttributeResponse)await context.Reader.ExecuteReadAsync(request, cancellationToken);
        return (info.Name, checkedColumn, response.AttributeMetadata);
    }

    /// <summary>Reads the choice of the arguments: <c>table</c> and <c>column</c> (a choice column) or <c>optionSet</c>.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="context">The call context.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The choice and its options.</returns>
    public static async Task<ChoiceState> ChoiceAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        if (arguments.OptionalString(OptionSetArgument) is not { } name)
        {
            var (table, column, definition) = await ColumnAsync(context, arguments.RequiredString(TableArgument), arguments.RequiredString(ColumnArgument), cancellationToken);
            var optionSet = EnsureChoice(table, column, definition);
            return new ChoiceState(new ChoiceTarget(table, column.Name, null), [.. optionSet.Options], optionSet.IsGlobal == true ? optionSet.Name : null);
        }

        if (arguments.Has(TableArgument) || arguments.Has(ColumnArgument))
        {
            throw ToolArguments.Invalid(OptionSetArgument);
        }

        var response = (RetrieveOptionSetResponse)await context.Reader.RetrieveOptionSetAsync(new RetrieveOptionSetRequest { Name = name, RetrieveAsIfPublished = true }, cancellationToken);
        var global = response.OptionSetMetadata as OptionSetMetadata ?? throw new D365Exception(McpErrorKeys.ChoiceSetUnknown, new TranslationArgument("name", name));
        return new ChoiceState(new ChoiceTarget(null, null, global.Name), [.. global.Options], global.Name);
    }

    /// <summary>Reads the provisioned language codes.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The codes, ordered.</returns>
    public static async Task<IReadOnlyList<int>> LanguagesAsync(ToolContext context, CancellationToken cancellationToken)
    {
        var response = (RetrieveProvisionedLanguagesResponse)await context.Reader.ExecuteReadAsync(new RetrieveProvisionedLanguagesRequest(), cancellationToken);
        return [.. response.RetrieveProvisionedLanguages.Order()];
    }

    /// <summary>Writes a label as an object of texts by language code, ordered by code.</summary>
    /// <param name="label">The label.</param>
    /// <returns>The object.</returns>
    public static JsonObject Texts(Label? label)
    {
        var texts = new JsonObject();
        foreach (var item in (label?.LocalizedLabels ?? []).OrderBy(item => item.LanguageCode))
        {
            texts[Code(item.LanguageCode)] = item.Label;
        }

        return texts;
    }

    /// <summary>Writes a language code as a JSON property name.</summary>
    /// <param name="language">The code.</param>
    /// <returns>The name.</returns>
    public static string Code(int language) => language.ToString(CultureInfo.InvariantCulture);

    /// <summary>Exports a solution as unmanaged zip.</summary>
    /// <param name="reader">The read operations.</param>
    /// <param name="solution">The unique name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The exported solution.</returns>
    public static async Task<ExportedSolution> ExportAsync(IDataverseReader reader, string solution, CancellationToken cancellationToken)
    {
        var response = (ExportSolutionResponse)await reader.ExecuteReadAsync(new ExportSolutionRequest { SolutionName = solution, Managed = false }, cancellationToken);
        return ExportedSolution.Read(response.ExportSolutionFile);
    }

    /// <summary>Imports a minimal unmanaged zip synchronously, then publishes the changed component.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="zip">The zip.</param>
    /// <param name="target">The table or the global choice to publish.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public static async Task ImportAsync(IDataverseWriter writer, byte[] zip, ChoiceTarget target, CancellationToken cancellationToken)
    {
        await writer.ExecuteAsync(
            new ImportSolutionRequest { CustomizationFile = zip, OverwriteUnmanagedCustomizations = true, PublishWorkflows = false, ImportJobId = Guid.NewGuid() },
            cancellationToken);
        await PublishAsync(writer, target, cancellationToken);
    }

    /// <summary>Publishes a table (with its ribbon) or a global choice.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="target">The table (only <see cref="ChoiceTarget.Table"/> is used) or the global choice.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public static Task PublishAsync(IDataverseWriter writer, ChoiceTarget target, CancellationToken cancellationToken) =>
        writer.ExecuteAsync(new PublishXmlRequest { ParameterXml = PublishXml(target) }, cancellationToken);

    /// <summary>The <c>PublishXml</c> parameter for a table or a global choice.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The XML.</returns>
    public static string PublishXml(ChoiceTarget target)
    {
        var tables = target.Table is { } table ? "<entities><entity>" + SecurityElement.Escape(table) + "</entity></entities>" : string.Empty;
        var choices = target.OptionSet is { } name ? "<optionsets><optionset>" + SecurityElement.Escape(name) + "</optionset></optionsets>" : string.Empty;
        return "<importexportxml>" + tables + choices + "</importexportxml>";
    }

    /// <summary>The result fields of an executed customization: what was published and the repository reminder.</summary>
    /// <param name="target">The published target.</param>
    /// <returns>The fields.</returns>
    public static JsonObject Outcome(ChoiceTarget target) => new()
    {
        ["published"] = target.Name,
        ["nextStep"] = Errors.EnglishMessages.Default.Text(McpTextKeys.CustomizingNextStep),
    };

    /// <summary>Adds as many items as the response budget allows under <paramref name="name"/>; marks a cut response as truncated.</summary>
    /// <param name="payload">The response without the items.</param>
    /// <param name="name">The property of the item list.</param>
    /// <param name="items">The items in output order.</param>
    /// <param name="budget">The response budget in characters.</param>
    /// <returns>The response and the number of items it holds.</returns>
    public static (JsonObject Payload, int Taken) Shape(JsonObject payload, string name, List<JsonNode> items, int budget) =>
        new Safeguards.ResponseBudget(budget).Shape(items, count => Envelope(payload, name, items, count), 0);

    private static JsonObject Envelope(JsonObject payload, string name, List<JsonNode> items, int count)
    {
        var shaped = (JsonObject)payload.DeepClone();
        shaped[name] = new JsonArray([.. items.Take(count).Select(item => item.DeepClone())]);
        if (count < items.Count)
        {
            shaped["truncated"] = true;
        }

        return shaped;
    }

    private static OptionSetMetadata EnsureChoice(string table, ColumnInfo column, AttributeMetadata definition) =>
        ChoiceTypes.Contains(column.Type) && definition is EnumAttributeMetadata { OptionSet: { } optionSet }
            ? optionSet
            : throw new D365Exception(McpErrorKeys.NotAChoice, new TranslationArgument("table", table), new TranslationArgument("column", column.Name));
}
