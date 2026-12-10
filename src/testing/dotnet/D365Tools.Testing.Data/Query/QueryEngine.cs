// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data.Metadata;
using D365Tools.Testing.Data.Storage;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>Runs <c>RetrieveMultiple</c>: QueryExpression, QueryByAttribute and FetchXml share one implementation.</summary>
internal sealed class QueryEngine(RowStore store, MetadataRegistry metadata, ServiceDiagnostics diagnostics)
{
    public EntityCollection Run(QueryBase query)
    {
        var expression = Translate(query);
        QuerySupport.Validate(expression);
        var links = expression.LinkEntities.Select((link, index) => new AliasedLink(link, index)).ToList();
        CheckMetadata(expression, links);
        WarnAllColumns(expression, links);

        var rows = store.Rows(expression.EntityName).Select(row => new QueryRow(row));
        rows = links.Aggregate(rows, (current, link) => current.SelectMany(row => Join(row, link)));
        var matching = rows.Where(row => FilterEvaluator.Matches(expression.Criteria, row))
            .OrderBy(row => row, new RowOrder(expression.Orders))
            .Take(expression.TopCount ?? int.MaxValue)
            .ToList();

        var primaryId = metadata.PrimaryIdOf(expression.EntityName);
        return Paging.Page(matching, expression.PageInfo, expression.EntityName, primaryId, row => Project(row, expression, links, primaryId));
    }

    private static QueryExpression Translate(QueryBase query)
    {
        return query switch
        {
            FetchExpression fetch => FetchXmlReader.Read(fetch.Query),
            QueryByAttribute byAttribute => FromAttributes(byAttribute),
            _ => (QueryExpression)query,
        };
    }

    private static QueryExpression FromAttributes(QueryByAttribute query)
    {
        var expression = new QueryExpression(query.EntityName)
        {
            ColumnSet = query.ColumnSet,
            TopCount = query.TopCount,
            PageInfo = query.PageInfo,
        };
        expression.Orders.AddRange(query.Orders);
        for (var index = 0; index < query.Attributes.Count; index++)
        {
            expression.Criteria.AddCondition(query.Attributes[index], ConditionOperator.Equal, query.Values[index]);
        }

        return expression;
    }

    private List<QueryRow> Join(QueryRow row, AliasedLink aliased)
    {
        var link = aliased.Link;
        var from = row.Root.GetAttributeValue<object>(link.LinkFromAttributeName);
        var matches = store.Rows(link.LinkToEntityName)
            .Where(candidate => ValueComparer.AreEqual(from, candidate.GetAttributeValue<object>(link.LinkToAttributeName))
                && FilterEvaluator.Matches(link.LinkCriteria, new QueryRow(candidate)))
            .Select(candidate => row.With(aliased.Alias, candidate))
            .ToList();
        if (matches.Count == 0 && link.JoinOperator == JoinOperator.LeftOuter)
        {
            matches.Add(row.With(aliased.Alias, null));
        }

        return matches;
    }

    private static Entity Project(QueryRow row, QueryExpression query, IEnumerable<AliasedLink> links, string primaryId)
    {
        var result = Projection.Project(row.Root, query.ColumnSet, primaryId);
        foreach (var aliased in links)
        {
            var linked = row.Linked(aliased.Alias);
            var columns = linked is null ? [] : Projection.Columns(linked, aliased.Link.Columns);
            foreach (var column in columns)
            {
                result[aliased.Alias + "." + column.Key] = new AliasedValue(aliased.Link.LinkToEntityName, column.Key, RowCopy.Value(column.Value));
            }
        }

        return result;
    }

    private void CheckMetadata(QueryExpression query, IEnumerable<AliasedLink> links)
    {
        var main = query.ColumnSet.Columns
            .Concat(Attributes(query.Criteria))
            .Concat(query.Orders.Select(order => order.AttributeName))
            .Concat(query.LinkEntities.Select(link => link.LinkFromAttributeName));
        metadata.ValidateColumns(query.EntityName, main);
        foreach (var aliased in links)
        {
            var link = aliased.Link;
            metadata.ValidateColumns(link.LinkToEntityName, link.Columns.Columns.Concat(Attributes(link.LinkCriteria)).Concat([link.LinkToAttributeName]));
        }
    }

    /// <summary>Columns of the conditions that refer to the filtered table itself (not to a link alias).</summary>
    private static IEnumerable<string> Attributes(FilterExpression filter)
    {
        return filter.Conditions.Where(condition => string.IsNullOrEmpty(condition.EntityName)).Select(condition => condition.AttributeName)
            .Concat(filter.Filters.SelectMany(Attributes));
    }

    private void WarnAllColumns(QueryExpression query, IEnumerable<AliasedLink> links)
    {
        var tables = links.Where(aliased => aliased.Link.Columns.AllColumns).Select(aliased => aliased.Link.LinkToEntityName);
        var all = query.ColumnSet.AllColumns ? new[] { query.EntityName }.Concat(tables) : tables;
        foreach (var table in all)
        {
            diagnostics.Warn(Faults.Format("RetrieveMultiple of '{0}' requests all columns; request only the columns you need.", table));
        }
    }

    private sealed class AliasedLink(LinkEntity link, int index)
    {
        public LinkEntity Link { get; } = link;

        /// <summary>The alias, or the default alias Dataverse would assign (table name and position).</summary>
        public string Alias { get; } = link.EntityAlias ?? link.LinkToEntityName + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class RowOrder(DataCollection<OrderExpression> orders) : IComparer<QueryRow>
    {
        public int Compare(QueryRow? x, QueryRow? y)
        {
            foreach (var order in orders)
            {
                var result = CompareValues(x!.Root.GetAttributeValue<object>(order.AttributeName), y!.Root.GetAttributeValue<object>(order.AttributeName));
                if (result != 0)
                {
                    return order.OrderType == OrderType.Descending ? -result : result;
                }
            }

            return 0;
        }

        /// <summary>Null sorts first in ascending order, like SQL Server.</summary>
        private static int CompareValues(object? left, object? right)
        {
            var a = ValueComparer.Normalize(left);
            var b = ValueComparer.Normalize(right);
            if (a is null || b is null)
            {
                return (a is null ? 0 : 1) - (b is null ? 0 : 1);
            }

            return Math.Sign(ValueComparer.Compare(a, b));
        }
    }
}
