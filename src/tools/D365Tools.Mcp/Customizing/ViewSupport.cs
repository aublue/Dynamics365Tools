// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Customizing;

/// <summary>A system view (<c>savedquery</c>) as the view tools read it.</summary>
/// <param name="Id">The id.</param>
/// <param name="Name">The name in the user's language.</param>
/// <param name="Table">The table it belongs to.</param>
/// <param name="QueryType">The query type.</param>
/// <param name="Query">The FetchXML and layout.</param>
internal sealed record ViewRecord(Guid Id, string Name, string Table, int QueryType, ViewQuery Query)
{
    /// <summary>The table of system views.</summary>
    public const string Entity = "savedquery";

    /// <summary>The solution component type of system views.</summary>
    public const int ComponentType = 26;

    /// <summary>The primary key column.</summary>
    public const string IdColumn = "savedqueryid";

    /// <summary>The name column.</summary>
    public const string NameColumn = "name";

    /// <summary>The description column.</summary>
    public const string DescriptionColumn = "description";

    /// <summary>The table column.</summary>
    public const string TableColumn = "returnedtypecode";

    /// <summary>The query type column.</summary>
    public const string QueryTypeColumn = "querytype";

    /// <summary>The default flag column.</summary>
    public const string DefaultColumn = "isdefault";

    /// <summary>The FetchXML column.</summary>
    public const string FetchColumn = "fetchxml";

    /// <summary>The layout column.</summary>
    public const string LayoutColumn = "layoutxml";

    /// <summary>The columns the summary needs.</summary>
    public static readonly string[] SummaryColumns =
        [IdColumn, NameColumn, TableColumn, QueryTypeColumn, DefaultColumn, "isquickfindquery", "statecode", "ismanaged", "iscustomizable", "canbedeleted"];

    /// <summary>Gets the description in the user's language.</summary>
    public string? Description { get; init; }

    /// <summary>Gets a value indicating whether it is the default view of its type.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Gets a value indicating whether it is the quick find view.</summary>
    public bool IsQuickFind { get; init; }

    /// <summary>Gets a value indicating whether it is active.</summary>
    public bool Active { get; init; }

    /// <summary>Gets a value indicating whether it comes from a managed solution.</summary>
    public bool Managed { get; init; }

    /// <summary>Gets a value indicating whether it may be customized.</summary>
    public bool Customizable { get; init; }

    /// <summary>Gets a value indicating whether it may be deleted (false for views the system requires).</summary>
    public bool CanBeDeleted { get; init; }

    /// <summary>Gets a value indicating whether it is a public view.</summary>
    public bool IsPublic => QueryType == ViewQueryTypes.Public;

    /// <summary>Reads a view by id; the table must be allowed by the access policy.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The view.</returns>
    public static async Task<ViewRecord> ReadAsync(ToolContext context, Guid id, CancellationToken cancellationToken)
    {
        var entity = await context.Reader.RetrieveAsync(Entity, id, new ColumnSet([.. SummaryColumns, DescriptionColumn, FetchColumn, LayoutColumn]), cancellationToken);
        var view = From(entity, withQuery: true);
        context.Settings.Access.EnsureTable(view.Table);
        return view;
    }

    /// <summary>Maps a <c>savedquery</c> row.</summary>
    /// <param name="entity">The row.</param>
    /// <param name="withQuery">Whether the row has the FetchXML and layout.</param>
    /// <returns>The view.</returns>
    public static ViewRecord From(Entity entity, bool withQuery) => new(
        entity.Id == Guid.Empty ? entity.GetAttributeValue<Guid>(IdColumn) : entity.Id,
        Text(entity, NameColumn),
        Text(entity, TableColumn),
        entity.GetAttributeValue<int>(QueryTypeColumn),
        withQuery ? ViewQuery.Parse(Text(entity, FetchColumn), Text(entity, LayoutColumn)) : null!)
    {
        Description = entity.GetAttributeValue<string>(DescriptionColumn),
        IsDefault = entity.GetAttributeValue<bool>(DefaultColumn),
        IsQuickFind = entity.GetAttributeValue<bool>("isquickfindquery"),
        Active = entity.GetAttributeValue<OptionSetValue>("statecode") is not { Value: not 0 },
        Managed = entity.GetAttributeValue<bool>("ismanaged"),
        Customizable = Allowed(entity, "iscustomizable"),
        CanBeDeleted = Allowed(entity, "canbedeleted"),
    };

    /// <summary>The summary fields of list and describe.</summary>
    /// <returns>The fields.</returns>
    public JsonObject Summary() => new()
    {
        ["id"] = Id.ToString(),
        ["name"] = Name,
        ["queryType"] = QueryType,
        ["queryTypeName"] = ViewQueryTypes.Name(QueryType),
        ["isDefault"] = IsDefault,
        ["isQuickFind"] = IsQuickFind,
        ["state"] = Active ? "active" : "inactive",
        ["managed"] = Managed,
        ["customizable"] = Customizable,
        ["canBeDeleted"] = CanBeDeleted,
    };

    private static string Text(Entity entity, string column) => entity.GetAttributeValue<string>(column) ?? string.Empty;

    // A managed property that is not returned does not restrict anything; the platform checks again on write.
    private static bool Allowed(Entity entity, string column) => entity.GetAttributeValue<BooleanManagedProperty>(column)?.Value != false;

    /// <summary>Checks that the view may be changed.</summary>
    /// <returns>The view.</returns>
    public ViewRecord EnsureCustomizable() =>
        Customizable ? this : throw new D365Exception(McpErrorKeys.ViewNotCustomizable, new TranslationArgument("view", Name));

    /// <summary>Checks that the view is a public view.</summary>
    /// <returns>The view.</returns>
    public ViewRecord EnsurePublic() =>
        IsPublic ? this : throw new D365Exception(McpErrorKeys.ViewNotPublic, new TranslationArgument("view", Name), new TranslationArgument("queryType", ViewQueryTypes.Name(QueryType)));
}

/// <summary>Metadata, labels and the shared requests of the view tools.</summary>
internal static class ViewSupport
{
    /// <summary>The argument that names a view by id.</summary>
    public const string ViewArgument = "view";

    /// <summary>
    /// Reads the type codes, keys, primary names and columns (with their read and grid flags) of the tables of a view
    /// in one <c>RetrieveMetadataChanges</c> call. Every table must be allowed by the access policy; tables that do
    /// not exist are missing from the schema, which the view checks report.
    /// </summary>
    /// <param name="context">The call context.</param>
    /// <param name="tables">The tables.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The schema.</returns>
    public static async Task<ViewSchema> SchemaAsync(ToolContext context, IReadOnlyList<string> tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables)
        {
            context.Settings.Access.EnsureTable(table);
        }

        var criteria = new MetadataFilterExpression(LogicalOperator.Or);
        foreach (var table in tables)
        {
            criteria.Conditions.Add(new MetadataConditionExpression(nameof(EntityMetadata.LogicalName), MetadataConditionOperator.Equals, table.ToLowerInvariant()));
        }

        var response = (RetrieveMetadataChangesResponse)await context.Reader.RetrieveMetadataChangesAsync(SchemaRequest(criteria), cancellationToken);
        return new ViewSchema(response.EntityMetadata.Select(Table));
    }

    /// <summary>
    /// Reads the type code of a table with one <c>RetrieveMetadataChanges</c> call. Queries on
    /// <c>savedquery.returnedtypecode</c> need it: Dataverse 9.1 rejects the table name there.
    /// </summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The type code.</returns>
    public static async Task<int> TypeCodeAsync(ToolContext context, string table, CancellationToken cancellationToken)
    {
        var criteria = new MetadataFilterExpression(LogicalOperator.And);
        criteria.Conditions.Add(new MetadataConditionExpression(nameof(EntityMetadata.LogicalName), MetadataConditionOperator.Equals, table.ToLowerInvariant()));
        var request = new RetrieveMetadataChangesRequest
        {
            Query = new EntityQueryExpression { Criteria = criteria, Properties = new MetadataPropertiesExpression(nameof(EntityMetadata.LogicalName), nameof(EntityMetadata.ObjectTypeCode)) },
        };
        var response = (RetrieveMetadataChangesResponse)await context.Reader.RetrieveMetadataChangesAsync(request, cancellationToken);
        return response.EntityMetadata.Select(entity => entity.ObjectTypeCode).FirstOrDefault()
            ?? throw new D365Exception(CustomizingErrorKeys.ViewTableUnknown, new TranslationArgument("table", table));
    }

    /// <summary>The metadata request of <see cref="SchemaAsync"/>.</summary>
    /// <param name="criteria">The table filter.</param>
    /// <returns>The request.</returns>
    internal static RetrieveMetadataChangesRequest SchemaRequest(MetadataFilterExpression criteria) => new()
    {
        Query = new EntityQueryExpression
        {
            Criteria = criteria,
            Properties = new MetadataPropertiesExpression(
                nameof(EntityMetadata.LogicalName),
                nameof(EntityMetadata.ObjectTypeCode),
                nameof(EntityMetadata.PrimaryIdAttribute),
                nameof(EntityMetadata.PrimaryNameAttribute),
                nameof(EntityMetadata.Attributes)),
            AttributeQuery = new AttributeQueryExpression
            {
                Properties = new MetadataPropertiesExpression(
                    nameof(AttributeMetadata.LogicalName),
                    nameof(AttributeMetadata.IsValidForRead),
                    nameof(AttributeMetadata.IsValidForGrid)),
            },
        },
    };

    /// <summary>Reads the labels of a view's name or description in every language.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="id">The view id.</param>
    /// <param name="column">The name or description column.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The label.</returns>
    public static async Task<Label?> LabelsAsync(ToolContext context, Guid id, string column, CancellationToken cancellationToken)
    {
        var request = new RetrieveLocLabelsRequest { EntityMoniker = new EntityReference(ViewRecord.Entity, id), AttributeName = column, IncludeUnpublished = true };
        return ((RetrieveLocLabelsResponse)await context.Reader.ExecuteReadAsync(request, cancellationToken)).Label;
    }

    /// <summary>The public default views of a table other than <paramref name="except"/>.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table.</param>
    /// <param name="except">The view to leave out.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Their ids and names.</returns>
    public static async Task<IReadOnlyList<ViewRecord>> OtherDefaultsAsync(ToolContext context, string table, Guid except, CancellationToken cancellationToken)
    {
        var query = new QueryExpression(ViewRecord.Entity) { ColumnSet = new ColumnSet(ViewRecord.IdColumn, ViewRecord.NameColumn, ViewRecord.TableColumn, ViewRecord.QueryTypeColumn) };
        query.Criteria.AddCondition(ViewRecord.TableColumn, ConditionOperator.Equal, await TypeCodeAsync(context, table, cancellationToken));
        query.Criteria.AddCondition(ViewRecord.QueryTypeColumn, ConditionOperator.Equal, ViewQueryTypes.Public);
        query.Criteria.AddCondition(ViewRecord.DefaultColumn, ConditionOperator.Equal, true);
        query.Criteria.AddCondition(ViewRecord.IdColumn, ConditionOperator.NotEqual, except);
        var rows = await context.Reader.RetrieveMultipleAsync(query, cancellationToken);
        return [.. rows.Entities.Select(row => ViewRecord.From(row, withQuery: false))];
    }

    /// <summary>Makes views no longer the default and adds them to the solution, so the export stays consistent.</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="views">The former default views.</param>
    /// <param name="solution">The developer solution.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public static async Task ClearDefaultsAsync(IDataverseWriter writer, IReadOnlyList<ViewRecord> views, string solution, CancellationToken cancellationToken)
    {
        foreach (var view in views)
        {
            await writer.UpdateAsync(new Entity(ViewRecord.Entity, view.Id) { [ViewRecord.DefaultColumn] = false }, cancellationToken);
            await AddToSolutionAsync(writer, view.Id, solution, cancellationToken);
        }
    }

    /// <summary>Adds a view to the developer solution (nothing happens when it is in it already).</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="id">The view id.</param>
    /// <param name="solution">The solution unique name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public static Task AddToSolutionAsync(IDataverseWriter writer, Guid id, string solution, CancellationToken cancellationToken) =>
        writer.ExecuteAsync(
            new AddSolutionComponentRequest { ComponentId = id, ComponentType = ViewRecord.ComponentType, SolutionUniqueName = solution, AddRequiredComponents = false },
            cancellationToken);

    /// <summary>The structured content of a view as JSON: layout, columns, sort, filter and links.</summary>
    /// <param name="query">The query.</param>
    /// <returns>The object.</returns>
    public static JsonObject Shape(ViewQuery query)
    {
        var shape = query.Shape();
        var layout = query.Layout;
        return new JsonObject
        {
            ["layout"] = new JsonObject { ["object"] = layout.ObjectTypeCode, ["jump"] = layout.Jump, ["rowId"] = layout.RowId },
            ["columns"] = new JsonArray([.. shape.Columns.Select(column => (JsonNode)new JsonObject { ["name"] = column.Name, ["width"] = column.Width })]),
            ["sort"] = new JsonArray([.. shape.Sort.Select(sort => (JsonNode)new JsonObject { ["column"] = sort.Column, ["descending"] = sort.Descending })]),
            ["filter"] = shape.Filter is null ? null : Filter(shape.Filter),
            ["links"] = new JsonArray([.. shape.Links.Select(Link)]),
        };
    }

    private static ViewTable Table(EntityMetadata entity) => new(
        entity.LogicalName,
        entity.ObjectTypeCode ?? 0,
        entity.PrimaryIdAttribute ?? string.Empty,
        entity.PrimaryNameAttribute,
        (entity.Attributes ?? []).ToDictionary(
            attribute => attribute.LogicalName,
            attribute => new ViewColumnInfo(attribute.IsValidForRead ?? true, attribute.IsValidForGrid ?? true),
            StringComparer.OrdinalIgnoreCase));

    private static JsonObject Filter(ViewFilter filter)
    {
        var json = new JsonObject { ["type"] = filter.Type };
        if (filter.QuickFind)
        {
            json["quickFind"] = true;
        }

        json["conditions"] = new JsonArray([.. filter.Conditions.Select(Condition)]);
        if (filter.Filters.Count > 0)
        {
            json["filters"] = new JsonArray([.. filter.Filters.Select(item => (JsonNode)Filter(item))]);
        }

        return json;
    }

    private static JsonNode Condition(ViewCondition condition)
    {
        var json = new JsonObject { ["column"] = condition.Column, ["operator"] = condition.Operator };
        if (ViewOperators.IsList(condition.Operator) || condition.Values.Count > 1)
        {
            json["values"] = new JsonArray([.. condition.Values.Select(value => (JsonNode)value)]);
        }
        else if (condition.Values.Count == 1)
        {
            json["value"] = condition.Values[0];
        }

        return json;
    }

    private static JsonNode Link(ViewLink link)
    {
        var json = new JsonObject { ["alias"] = link.Alias, ["table"] = link.Table, ["from"] = link.From, ["to"] = link.To, ["linkType"] = link.LinkType };
        if (link.Filter is not null)
        {
            json["filter"] = Filter(link.Filter);
        }

        if (link.Links.Count > 0)
        {
            json["links"] = new JsonArray([.. link.Links.Select(Link)]);
        }

        return json;
    }
}
