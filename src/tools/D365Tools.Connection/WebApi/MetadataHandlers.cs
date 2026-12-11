// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;

namespace D365Tools.Connection.WebApi;

/// <summary>The metadata messages: <c>EntityDefinitions</c>, <c>GlobalOptionSetDefinitions</c> and <c>RetrieveMetadataChanges</c>.</summary>
internal static class MetadataMessages
{
    private static readonly (DeletedMetadataFilters Filter, string Name)[] DeletedNames =
    [
        (DeletedMetadataFilters.Entity, "Default"),
        (DeletedMetadataFilters.Attribute, "Attribute"),
        (DeletedMetadataFilters.Relationship, "Relationship"),
        (DeletedMetadataFilters.Label, "Label"),
        (DeletedMetadataFilters.OptionSet, "OptionSet"),
    ];

    /// <summary>The path of one table definition, by logical name or metadata id.</summary>
    /// <param name="request">A request with <c>LogicalName</c> or <c>MetadataId</c>.</param>
    /// <returns>The path.</returns>
    public static string TablePath(OrganizationRequest request) =>
        "EntityDefinitions(" + Key(request, "LogicalName") + ")";

    /// <summary>The <c>$expand</c> of a table definition for the entity filters; keys are always included.</summary>
    /// <param name="filters">The filters.</param>
    /// <returns>The query string.</returns>
    public static string Expand(EntityFilters filters)
    {
        var parts = new List<string> { "Keys" };
        if (filters.HasFlag(EntityFilters.Attributes))
        {
            parts.Add("Attributes");
        }

        if (filters.HasFlag(EntityFilters.Relationships))
        {
            parts.Add("OneToManyRelationships,ManyToOneRelationships,ManyToManyRelationships");
        }

        return "?$expand=" + string.Join(",", parts);
    }

    /// <summary><c>RetrieveAllEntities</c>: all table definitions in one call (choice options are not expanded).</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler RetrieveAllEntities() =>
        new MessageHandler<RetrieveAllEntitiesResponse>(
            "RetrieveAllEntities",
            request => new WebApiOperation(HttpMethod.Get, "EntityDefinitions" + Expand(RequestParameters.Get<EntityFilters>(request, "EntityFilters"))),
            body => Rename(body, "value", nameof(RetrieveAllEntitiesResponse.EntityMetadata)));

    /// <summary><c>RetrieveOptionSet</c>: one global choice by name or metadata id.</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler RetrieveOptionSet() =>
        new MessageHandler<RetrieveOptionSetResponse>(
            "RetrieveOptionSet",
            request => new WebApiOperation(HttpMethod.Get, "GlobalOptionSetDefinitions(" + Key(request, "Name") + ")"),
            body => new JsonObject { [nameof(RetrieveOptionSetResponse.OptionSetMetadata)] = body });

    /// <summary><c>RetrieveMetadataChanges</c>: the function with the query, the version stamp and the deleted filters as aliases.</summary>
    /// <returns>The handler.</returns>
    public static IRequestHandler RetrieveMetadataChanges() =>
        new MessageHandler<RetrieveMetadataChangesResponse>("RetrieveMetadataChanges", ChangesOperation);

    /// <summary>The Web API names of deleted-metadata filters (<c>Entity</c> is <c>Default</c> there).</summary>
    /// <param name="filters">The filters.</param>
    /// <returns>The enum literal.</returns>
    internal static string DeletedFilters(DeletedMetadataFilters filters) =>
        "Microsoft.Dynamics.CRM.DeletedMetadataFilters'"
        + string.Join(",", DeletedNames.Where(pair => filters.HasFlag(pair.Filter)).Select(pair => pair.Name)) + "'";

    private static WebApiOperation ChangesOperation(OrganizationRequest request)
    {
        var aliases = new List<(string Parameter, string Value)>();
        if (RequestParameters.Get<EntityQueryExpression>(request, "Query") is { } query)
        {
            aliases.Add(("Query", MetadataQueryWriter.Write(query).ToJsonString()));
        }

        if (RequestParameters.Get<string>(request, "ClientVersionStamp") is { } stamp)
        {
            aliases.Add(("ClientVersionStamp", ODataText.Quote(stamp)));
        }

        if (request.Parameters.TryGetValue("DeletedMetadataFilters", out var deleted) && deleted is DeletedMetadataFilters filters)
        {
            aliases.Add(("DeletedMetadataFilters", DeletedFilters(filters)));
        }

        var parameters = string.Join(",", aliases.Select((alias, index) => alias.Parameter + "=@p" + index));
        var values = string.Join("&", aliases.Select((alias, index) => "@p" + index + "=" + Uri.EscapeDataString(alias.Value)));
        return new WebApiOperation(HttpMethod.Get, "RetrieveMetadataChanges(" + parameters + ")" + (values.Length == 0 ? string.Empty : "?" + values));
    }

    private static string Key(OrganizationRequest request, string nameParameter) =>
        RequestParameters.Get<string>(request, nameParameter) is { Length: > 0 } name
            ? nameParameter + "=" + ODataText.Quote(name)
            : RequestParameters.Get<Guid>(request, "MetadataId").ToString();

    private static JsonObject Rename(JsonObject body, string from, string to)
    {
        var node = body[from];
        body.Remove(from);
        return new JsonObject { [to] = node };
    }
}

/// <summary>
/// <c>RetrieveEntity</c>: one <c>EntityDefinitions</c> call; with attributes, the options of choice, multi-select,
/// state, status and yes/no columns follow in one <c>$batch</c> call, because the Web API does not expand them with
/// the attributes.
/// </summary>
internal sealed class RetrieveEntityHandler : IRequestHandler
{
    private static readonly string[] ChoiceTypes = ["Picklist", "MultiSelectPicklist", "State", "Status", "Boolean"];

    /// <inheritdoc/>
    public string RequestName => "RetrieveEntity";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var filters = RequestParameters.Get<EntityFilters>(request, "EntityFilters");
        var path = MetadataMessages.TablePath(request);
        var body = (await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, path + MetadataMessages.Expand(filters)), cancellationToken)).Body!;
        var metadata = (EntityMetadata)SdkJsonReader.Read(body, typeof(EntityMetadata))!;
        if (filters.HasFlag(EntityFilters.Attributes))
        {
            var operations = ChoiceTypes.Select(type => new WebApiOperation(HttpMethod.Get, path + "/Attributes/Microsoft.Dynamics.CRM." + type + "AttributeMetadata?$select=LogicalName&$expand=OptionSet"));
            AddOptions(metadata, await session.Transport.SendBatchAsync([.. operations], atomic: false, cancellationToken));
        }

        return new RetrieveEntityResponse { Results = { [nameof(RetrieveEntityResponse.EntityMetadata)] = metadata } };
    }

    private static void AddOptions(EntityMetadata metadata, IReadOnlyList<WebApiResult> results)
    {
        var columns = (metadata.Attributes ?? []).ToDictionary(column => column.LogicalName, StringComparer.Ordinal);
        foreach (var item in results.SelectMany(Items))
        {
            if ((item["LogicalName"] as JsonValue)?.GetValue<string>() is { } name && columns.TryGetValue(name, out var column))
            {
                var property = column.GetType().GetProperty("OptionSet");
                property?.SetValue(column, SdkJsonReader.Read(item["OptionSet"], property.PropertyType));
            }
        }
    }

    private static IEnumerable<JsonObject> Items(WebApiResult result) =>
        (result.Body?["value"] as JsonArray ?? []).OfType<JsonObject>();
}

/// <summary>Writes an <see cref="EntityQueryExpression"/> as the JSON parameter of <c>RetrieveMetadataChanges</c>.</summary>
internal static class MetadataQueryWriter
{
    /// <summary>Writes the query.</summary>
    /// <param name="query">The query.</param>
    /// <returns>The JSON.</returns>
    public static JsonObject Write(EntityQueryExpression query)
    {
        var json = Base(query);
        Add(json, "AttributeQuery", query.AttributeQuery);
        Add(json, "RelationshipQuery", query.RelationshipQuery);
        Add(json, "KeyQuery", query.KeyQuery);
        if (query.LabelQuery is { } labels)
        {
            json["LabelQuery"] = new JsonObject { ["FilterLanguages"] = new JsonArray([.. labels.FilterLanguages.Select(language => JsonValue.Create(language))]) };
        }

        return json;
    }

    private static void Add(JsonObject json, string name, MetadataQueryExpression? query)
    {
        if (query is not null)
        {
            json[name] = Base(query);
        }
    }

    private static JsonObject Base(MetadataQueryExpression query)
    {
        var json = new JsonObject();
        if (query.Properties is { } properties)
        {
            json["Properties"] = new JsonObject
            {
                ["AllProperties"] = properties.AllProperties,
                ["PropertyNames"] = new JsonArray([.. properties.PropertyNames.Select(name => JsonValue.Create(name))]),
            };
        }

        if (query.Criteria is { Conditions.Count: > 0 } or { Filters.Count: > 0 })
        {
            json["Criteria"] = Filter(query.Criteria);
        }

        return json;
    }

    private static JsonObject Filter(MetadataFilterExpression filter) => new()
    {
        ["FilterOperator"] = filter.FilterOperator.ToString(),
        ["Conditions"] = new JsonArray([.. filter.Conditions.Select(Condition)]),
        ["Filters"] = new JsonArray([.. filter.Filters.Select(Filter)]),
    };

    private static JsonObject Condition(MetadataConditionExpression condition) => new()
    {
        ["PropertyName"] = condition.PropertyName,
        ["ConditionOperator"] = condition.ConditionOperator.ToString(),
        ["Value"] = new JsonObject
        {
            ["Type"] = condition.Value?.GetType().FullName,
            ["Value"] = condition.Value is null ? null : FetchXmlWriter.Text(condition.Value),
        },
    };
}
