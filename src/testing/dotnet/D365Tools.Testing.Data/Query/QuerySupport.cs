// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>Rejects query features the in-memory engine does not implement, with a message that lists what it does.</summary>
internal static class QuerySupport
{
    public static string Summary =>
        "Supported: conditions " + string.Join(", ", FilterEvaluator.SupportedOperators.OrderBy(o => o.ToString(), StringComparer.Ordinal))
        + "; AND/OR filters; one level of inner or outer link entities with aliases, columns and link criteria;"
        + " orders on the main table; TopCount; PageInfo paging with paging cookies; ColumnSet.";

    public static NotSupportedException NotSupported(string feature)
    {
        return new NotSupportedException(Faults.Format("{0} is not supported by the in-memory query engine. {1}", feature, Summary));
    }

    public static void Validate(QueryExpression query)
    {
        Require(!query.Distinct, "Distinct");
        ValidateFilter(query.Criteria);
        foreach (var link in query.LinkEntities)
        {
            Require(link.JoinOperator is JoinOperator.Inner or JoinOperator.LeftOuter, "Join operator " + link.JoinOperator);
            Require(link.LinkEntities.Count == 0, "A nested link entity");
            Require(link.Orders.Count == 0, "An order on a link entity");
            ValidateFilter(link.LinkCriteria);
        }
    }

    private static void ValidateFilter(FilterExpression filter)
    {
        foreach (var condition in filter.Conditions)
        {
            Require(FilterEvaluator.SupportedOperators.Contains(condition.Operator), "Condition operator " + condition.Operator);
        }

        foreach (var child in filter.Filters)
        {
            ValidateFilter(child);
        }
    }

    private static void Require(bool supported, string feature)
    {
        if (!supported)
        {
            throw NotSupported(feature);
        }
    }
}
