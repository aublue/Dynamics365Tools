// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.WebApi;

/// <summary><c>Retrieve</c>: <c>GET</c> of the row with <c>$select</c>; lookups are selected as <c>_column_value</c>.</summary>
internal sealed class RetrieveHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "Retrieve";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<EntityReference>(request, "Target")!;
        var columns = RequestParameters.Get<ColumnSet>(request, "ColumnSet") ?? new ColumnSet();
        var table = await session.Catalog.TableAsync(target.LogicalName, cancellationToken);
        var select = columns.AllColumns ? string.Empty : "?$select=" + string.Join(",", Columns(columns, table).Select(column => Select(table, column)));
        var result = await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, ODataText.Row(table.EntitySet, target.Id) + select), cancellationToken);
        var entity = EntityJsonReader.Read(result.Body!, table, new Dictionary<string, TableShape>());
        entity.Id = target.Id;
        return new RetrieveResponse { Results = { ["Entity"] = entity } };
    }

    // An empty column set selects only the primary id, like the SDK returns it.
    private static string[] Columns(ColumnSet columns, TableShape table) =>
        columns.Columns.Count == 0 ? [table.PrimaryId] : [.. columns.Columns];

    private static string Select(TableShape table, string column) =>
        table.Column(column) is { IsLookup: true } ? "_" + column + "_value" : column;
}

/// <summary>
/// <c>RetrieveMultiple</c>: every query type becomes FetchXML (<see cref="FetchQuery"/>), sent as <c>?fetchXml=</c>.
/// The FetchXML paging cookie and the more-records flag are passed on like the SDK does.
/// </summary>
internal sealed class RetrieveMultipleHandler : IRequestHandler
{
    private const string MoreRecords = "@Microsoft.Dynamics.CRM.morerecords";
    private const string PagingCookie = "@Microsoft.Dynamics.CRM.fetchxmlpagingcookie";
    private const string TotalCount = "@Microsoft.Dynamics.CRM.totalrecordcount";

    /// <inheritdoc/>
    public string RequestName => "RetrieveMultiple";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var query = FetchQuery.From(RequestParameters.Get<QueryBase>(request, "Query")!);
        var table = await session.Catalog.TableAsync(query.Table, cancellationToken);
        var linked = new Dictionary<string, TableShape>(StringComparer.Ordinal);
        foreach (var (alias, linkedTable) in query.Aliases)
        {
            linked[alias] = await session.Catalog.TableAsync(linkedTable, cancellationToken);
        }

        var path = table.EntitySet + "?fetchXml=" + Uri.EscapeDataString(query.FetchXml);
        var body = (await session.Transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), cancellationToken)).Body!;
        var rows = (body["value"] as JsonArray ?? []).OfType<JsonObject>().Select(row => EntityJsonReader.Read(row, table, linked));
        var collection = new EntityCollection([.. rows])
        {
            EntityName = table.Name,
            MoreRecords = (body[MoreRecords] as JsonValue)?.GetValue<bool>() ?? false,
            PagingCookie = Cookie((body[PagingCookie] as JsonValue)?.GetValue<string>()),
            TotalRecordCount = (body[TotalCount] as JsonValue)?.GetValue<int>() ?? -1,
        };
        return new RetrieveMultipleResponse { Results = { ["EntityCollection"] = collection } };
    }

    /// <summary>
    /// The SDK paging cookie inside the Web API annotation
    /// <c>&lt;cookie pagenumber="2" pagingcookie="%253ccookie…" /&gt;</c>: the attribute, URL-decoded twice.
    /// </summary>
    /// <param name="annotation">The annotation value, or <see langword="null"/>.</param>
    /// <returns>The paging cookie, or <see langword="null"/>.</returns>
    internal static string? Cookie(string? annotation) =>
        annotation is null || (string?)XElement.Parse(annotation).Attribute("pagingcookie") is not { } cookie
            ? null
            : Uri.UnescapeDataString(Uri.UnescapeDataString(cookie));
}
