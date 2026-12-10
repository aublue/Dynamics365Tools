// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Schema;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.ConfigData.Environment;

/// <summary>Reads rows and associations with paged queries that load only the transported columns.</summary>
internal sealed class EnvironmentReader
{
    /// <summary>The page size of every query.</summary>
    public const int PageSize = 5000;

    private readonly IOrganizationServiceAsync2 _service;
    private readonly CancellationToken _cancellationToken;

    /// <summary>Creates the reader.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    public EnvironmentReader(IOrganizationServiceAsync2 service, CancellationToken cancellationToken)
    {
        _service = service;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Reads the transported fields of all records of a table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The records.</returns>
    public Task<List<Entity>> RowsAsync(SchemaTable table) =>
        ReadAsync(Query(table.Name, table.PrimaryId, table.Columns.Select(column => column.Name), []));

    /// <summary>Reads the ids of the rows the schema filter selects.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The ids.</returns>
    public async Task<HashSet<Guid>> IdsAsync(SchemaTable table) =>
        (await ReadAsync(Query(table.Name, table.PrimaryId, [], table.Filter))).Select(row => row.Id).ToHashSet();

    /// <summary>Reads the associations of a many-to-many relationship from its intersect table.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <returns>The pairs of row ids: declaring table first.</returns>
    public async Task<List<(Guid From, Guid To)>> PairsAsync(SchemaRelationship relationship)
    {
        var rows = await ReadAsync(Query(relationship.IntersectTable, relationship.TableColumn, [relationship.OtherColumn], []));
        return rows.Select(row => (row.GetAttributeValue<Guid>(relationship.TableColumn), row.GetAttributeValue<Guid>(relationship.OtherColumn))).ToList();
    }

    private static QueryExpression Query(string table, string orderColumn, IEnumerable<string> columns, IReadOnlyList<SchemaCondition> filter)
    {
        var query = new QueryExpression(table)
        {
            ColumnSet = new ColumnSet([orderColumn, .. columns]),
            PageInfo = new PagingInfo { Count = PageSize, PageNumber = 1 },
        };
        query.AddOrder(orderColumn, OrderType.Ascending);
        foreach (var condition in filter)
        {
            query.Criteria.AddCondition(condition.ToExpression());
        }

        return query;
    }

    private async Task<List<Entity>> ReadAsync(QueryExpression query)
    {
        var rows = new List<Entity>();
        while (true)
        {
            var page = await _service.RetrieveMultipleAsync(query, _cancellationToken);
            rows.AddRange(page.Entities);
            if (!page.MoreRecords)
            {
                return rows;
            }

            query.PageInfo.PageNumber++;
            query.PageInfo.PagingCookie = page.PagingCookie;
        }
    }
}
