// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// The customization messages that map onto one Web API function or action: <c>RetrieveProvisionedLanguages</c>,
/// <c>RetrieveEntityRibbon</c> and <c>UpdateOptionValue</c>.
/// </summary>
internal static class CustomizationMessages
{
    /// <summary>The header that merges the given labels into the existing ones instead of replacing them.</summary>
    public const string MergeLabelsHeader = "MSCRM.MergeLabels";

    /// <summary>The header that adds a changed component to an unmanaged solution.</summary>
    public const string SolutionHeader = "MSCRM.SolutionUniqueName";

    /// <summary><c>RetrieveProvisionedLanguages</c>: the language codes of the environment.</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler RetrieveProvisionedLanguages() =>
        MessageHandler<RetrieveProvisionedLanguagesResponse>.Function("RetrieveProvisionedLanguages");

    /// <summary><c>RetrieveEntityRibbon</c>: the compressed merged ribbon of a table, with the location filter as an enum literal.</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler RetrieveEntityRibbon() =>
        new MessageHandler<RetrieveEntityRibbonResponse>("RetrieveEntityRibbon", RibbonOperation);

    /// <summary><c>UpdateOptionValue</c>: the action, with labels written as <c>Label</c> complex values.</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler UpdateOptionValue() =>
        new MessageHandler<UpdateOptionValueResponse>("UpdateOptionValue", request => new WebApiOperation(HttpMethod.Post, "UpdateOptionValue", Parameters(request)));

    /// <summary>Writes a label as the Web API <c>Label</c> complex type (only the localized labels).</summary>
    /// <param name="label">The label.</param>
    /// <returns>The JSON.</returns>
    public static JsonObject Label(Label label) => new()
    {
        ["LocalizedLabels"] = new JsonArray([.. label.LocalizedLabels.Select(item => (JsonNode)new JsonObject { ["Label"] = item.Label, ["LanguageCode"] = item.LanguageCode })]),
    };

    /// <summary>The headers of a metadata change: label merging and the solution to add the component to.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The headers.</returns>
    public static List<KeyValuePair<string, string>> Headers(OrganizationRequest request)
    {
        var headers = new List<KeyValuePair<string, string>> { new(MergeLabelsHeader, RequestParameters.Get<bool>(request, "MergeLabels") ? "true" : "false") };
        if (RequestParameters.Get<string>(request, "SolutionUniqueName") is { Length: > 0 } solution)
        {
            headers.Add(new(SolutionHeader, solution));
        }

        return headers;
    }

    private static JsonObject Parameters(OrganizationRequest request)
    {
        var body = new JsonObject();
        foreach (var (name, value) in request.Parameters)
        {
            body[name] = value is Label label ? Label(label) : EntityJsonWriter.Scalar(name, value);
        }

        return body;
    }

    // The SDK enum also names the full set "Default"; the server only knows the single locations and "All".
    private static string Locations(RibbonLocationFilters filter) =>
        filter == RibbonLocationFilters.All
            ? nameof(RibbonLocationFilters.All)
            : string.Join(",", new[] { RibbonLocationFilters.Form, RibbonLocationFilters.HomepageGrid, RibbonLocationFilters.SubGrid }.Where(location => filter.HasFlag(location)));

    private static WebApiOperation RibbonOperation(OrganizationRequest request)
    {
        var table = ODataText.Quote(RequestParameters.Get<string>(request, "EntityName")!);
        var filter = "Microsoft.Dynamics.CRM.RibbonLocationFilters'" + Locations(RequestParameters.Get<RibbonLocationFilters>(request, "RibbonLocationFilter")) + "'";
        return new WebApiOperation(
            HttpMethod.Get,
            "RetrieveEntityRibbon(EntityName=@p0,RibbonLocationFilter=@p1)?@p0=" + Uri.EscapeDataString(table) + "&@p1=" + Uri.EscapeDataString(filter));
    }
}

/// <summary>
/// <c>RetrieveAttribute</c>: one column definition; the options of choice, multi-select, state, status and yes/no
/// columns follow in a second call with the type cast, because the Web API does not expand them otherwise.
/// </summary>
internal sealed class RetrieveAttributeHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "RetrieveAttribute";

    /// <summary>The path of a column definition, by logical name or metadata id.</summary>
    /// <param name="table">The table logical name.</param>
    /// <param name="column">The column logical name, or null.</param>
    /// <param name="id">The column metadata id, used when there is no name.</param>
    /// <returns>The path.</returns>
    public static string ColumnPath(string table, string? column, Guid id) =>
        "EntityDefinitions(LogicalName=" + ODataText.Quote(table) + ")/Attributes("
        + (string.IsNullOrEmpty(column) ? id.ToString() : "LogicalName=" + ODataText.Quote(column)) + ")";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var path = ColumnPath(
            RequestParameters.Get<string>(request, "EntityLogicalName")!,
            RequestParameters.Get<string>(request, "LogicalName"),
            RequestParameters.Get<Guid>(request, "MetadataId"));
        var body = (await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), cancellationToken)).Body!;
        var attribute = (AttributeMetadata)SdkJsonReader.Read(body, typeof(AttributeMetadata))!;
        if (attribute.GetType().GetProperty("OptionSet") is { } property)
        {
            var options = await session.Transport.SendAsync(
                new WebApiOperation(HttpMethod.Get, path + "/Microsoft.Dynamics.CRM." + attribute.GetType().Name + "?$select=LogicalName&$expand=OptionSet"),
                cancellationToken);
            property.SetValue(attribute, SdkJsonReader.Read(options.Body?["OptionSet"], property.PropertyType));
        }

        return new RetrieveAttributeResponse { Results = { [nameof(RetrieveAttributeResponse.AttributeMetadata)] = attribute } };
    }
}

/// <summary>
/// <c>UpdateAttribute</c>, for label changes: the Web API replaces a column definition as a whole with <c>PUT</c>,
/// so the handler reads the current definition, replaces its <c>DisplayName</c> and <c>Description</c> with the labels
/// of the request (when set) and writes it back with the <c>MSCRM.MergeLabels</c> header. Other properties of the
/// request's attribute are not transferred.
/// </summary>
internal sealed class UpdateAttributeHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "UpdateAttribute";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var attribute = RequestParameters.Get<AttributeMetadata>(request, "Attribute")!;
        var path = RetrieveAttributeHandler.ColumnPath(RequestParameters.Get<string>(request, "EntityName")!, attribute.LogicalName, attribute.MetadataId.GetValueOrDefault());
        var definition = (await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), cancellationToken)).Body!;
        foreach (var annotation in definition.Select(pair => pair.Key).Where(key => key.StartsWith('@') && key != "@odata.type").ToList())
        {
            definition.Remove(annotation);
        }

        Replace(definition, "DisplayName", attribute.DisplayName);
        Replace(definition, "Description", attribute.Description);
        await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Put, path, definition) { Headers = CustomizationMessages.Headers(request) }, cancellationToken);
        return new UpdateAttributeResponse();
    }

    private static void Replace(JsonObject definition, string name, Label? label)
    {
        if (label is not null)
        {
            definition[name] = CustomizationMessages.Label(label);
        }
    }
}

/// <summary>
/// <c>RetrieveLocLabels</c>: the labels of a record attribute in every language (for example a view's name), as the
/// function with the record passed as an entity reference alias.
/// </summary>
internal sealed class RetrieveLocLabelsHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "RetrieveLocLabels";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var row = await LocLabels.RowAsync(request, session, cancellationToken);
        var path = "RetrieveLocLabels(EntityMoniker=@p0,AttributeName=@p1,IncludeUnpublished=@p2)?@p0="
            + Uri.EscapeDataString("{'@odata.id':'" + row + "'}")
            + "&@p1=" + Uri.EscapeDataString(ODataText.Quote(RequestParameters.Get<string>(request, "AttributeName")!))
            + "&@p2=" + (RequestParameters.Get<bool>(request, "IncludeUnpublished") ? "true" : "false");
        var body = (await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), cancellationToken)).Body;
        return new RetrieveLocLabelsResponse { Results = { [nameof(RetrieveLocLabelsResponse.Label)] = SdkJsonReader.Read(body?["Label"], typeof(Label)) } };
    }
}

/// <summary><c>SetLocLabels</c>: sets the labels of a record attribute per language, as the action with the record as <c>@odata.id</c>.</summary>
internal sealed class SetLocLabelsHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "SetLocLabels";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var labels = RequestParameters.Get<LocalizedLabel[]>(request, "Labels") ?? [];
        var body = new JsonObject
        {
            ["EntityMoniker"] = new JsonObject { ["@odata.id"] = await LocLabels.RowAsync(request, session, cancellationToken) },
            ["AttributeName"] = RequestParameters.Get<string>(request, "AttributeName"),
            ["Labels"] = new JsonArray([.. labels.Select(label => (JsonNode)new JsonObject { ["Label"] = label.Label, ["LanguageCode"] = label.LanguageCode })]),
        };
        await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Post, "SetLocLabels", body), cancellationToken);
        return new SetLocLabelsResponse();
    }
}

/// <summary>The record of the label messages.</summary>
internal static class LocLabels
{
    /// <summary>The relative row path of the request's <c>EntityMoniker</c>, such as <c>savedqueries(…)</c>.</summary>
    /// <param name="request">The request.</param>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The path.</returns>
    public static async Task<string> RowAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<EntityReference>(request, "EntityMoniker")!;
        return ODataText.Row(await session.Catalog.EntitySetAsync(target.LogicalName, cancellationToken), target.Id);
    }
}
