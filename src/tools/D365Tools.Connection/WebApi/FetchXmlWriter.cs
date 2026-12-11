// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Translates a <see cref="QueryExpression"/> or <see cref="QueryByAttribute"/> into FetchXML, the query language the
/// Web API takes unchanged. Link entities without an alias get <c>table1</c>, <c>table2</c> …, the names the SDK uses
/// for aliased values. Operators without a FetchXML equivalent here are refused with
/// <see cref="ConnectionErrorKeys.WebApiQueryUnsupported"/>.
/// </summary>
internal static class FetchXmlWriter
{
    private static readonly Dictionary<ConditionOperator, string> Operators = new()
    {
        [ConditionOperator.Equal] = "eq",
        [ConditionOperator.NotEqual] = "ne",
        [ConditionOperator.GreaterThan] = "gt",
        [ConditionOperator.GreaterEqual] = "ge",
        [ConditionOperator.LessThan] = "lt",
        [ConditionOperator.LessEqual] = "le",
        [ConditionOperator.Like] = "like",
        [ConditionOperator.NotLike] = "not-like",
        [ConditionOperator.BeginsWith] = "begins-with",
        [ConditionOperator.DoesNotBeginWith] = "not-begin-with",
        [ConditionOperator.EndsWith] = "ends-with",
        [ConditionOperator.DoesNotEndWith] = "not-end-with",
        [ConditionOperator.In] = "in",
        [ConditionOperator.NotIn] = "not-in",
        [ConditionOperator.Between] = "between",
        [ConditionOperator.NotBetween] = "not-between",
        [ConditionOperator.Null] = "null",
        [ConditionOperator.NotNull] = "not-null",
        [ConditionOperator.On] = "on",
        [ConditionOperator.OnOrBefore] = "on-or-before",
        [ConditionOperator.OnOrAfter] = "on-or-after",
        [ConditionOperator.EqualUserId] = "eq-userid",
        [ConditionOperator.NotEqualUserId] = "ne-userid",
        [ConditionOperator.EqualBusinessId] = "eq-businessid",
        [ConditionOperator.NotEqualBusinessId] = "ne-businessid",
        [ConditionOperator.Under] = "under",
        [ConditionOperator.Above] = "above",
        [ConditionOperator.ContainValues] = "contain-values",
        [ConditionOperator.DoesNotContainValues] = "not-contain-values",
    };

    /// <summary>Translates a query.</summary>
    /// <param name="query">The query.</param>
    /// <returns>The FetchXML.</returns>
    public static string Write(QueryExpression query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var fetch = new XElement("fetch", new XAttribute("mapping", "logical"));
        Flag(fetch, "distinct", query.Distinct);
        Flag(fetch, "no-lock", query.NoLock);
        Optional(fetch, "top", query.TopCount);
        Paging(fetch, query.PageInfo);
        var entity = new XElement("entity", new XAttribute("name", query.EntityName));
        Content(entity, query.ColumnSet, query.Criteria, query.Orders, query.LinkEntities, new Dictionary<string, int>(StringComparer.Ordinal));
        fetch.Add(entity);
        return fetch.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Translates a query by attribute: every attribute must equal its value.</summary>
    /// <param name="query">The query.</param>
    /// <returns>The FetchXML.</returns>
    public static string Write(QueryByAttribute query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var expression = new QueryExpression(query.EntityName) { ColumnSet = query.ColumnSet, TopCount = query.TopCount, PageInfo = query.PageInfo };
        for (var index = 0; index < query.Attributes.Count; index++)
        {
            expression.Criteria.AddCondition(query.Attributes[index], ConditionOperator.Equal, query.Values[index]);
        }

        expression.Orders.AddRange(query.Orders);
        return Write(expression);
    }

    /// <summary>Formats a condition value as FetchXML text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    internal static string Text(object value) => value switch
    {
        DateTime date => EntityJsonWriter.Utc(date).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        bool flag => flag ? "1" : "0",
        EntityReference reference => reference.Id.ToString("D"),
        OptionSetValue option => option.Value.ToString(CultureInfo.InvariantCulture),
        Money money => money.Value.ToString(CultureInfo.InvariantCulture),
        Enum choice => Convert.ToInt32(choice, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };

    private static void Content(XElement parent, ColumnSet? columns, FilterExpression? criteria, IEnumerable<OrderExpression> orders, IEnumerable<LinkEntity> links, Dictionary<string, int> aliases)
    {
        Columns(parent, columns);
        parent.Add(orders.Select(order => new XElement(
            "order",
            new XAttribute("attribute", order.AttributeName),
            new XAttribute("descending", order.OrderType == OrderType.Descending ? "true" : "false"))));
        if (criteria is not null && Filter(criteria) is { } filter)
        {
            parent.Add(filter);
        }

        parent.Add(links.Select(link => Link(link, aliases)));
    }

    private static void Columns(XElement parent, ColumnSet? columns)
    {
        if (columns is null)
        {
            return;
        }

        parent.Add(columns.AllColumns
            ? [new XElement("all-attributes")]
            : columns.Columns.Select(column => new XElement("attribute", new XAttribute("name", column))));
    }

    private static XElement Link(LinkEntity link, Dictionary<string, int> aliases)
    {
        var element = new XElement(
            "link-entity",
            new XAttribute("name", link.LinkToEntityName),
            new XAttribute("from", link.LinkToAttributeName),
            new XAttribute("to", link.LinkFromAttributeName),
            new XAttribute("link-type", link.JoinOperator == JoinOperator.LeftOuter ? "outer" : JoinType(link.JoinOperator)),
            new XAttribute("alias", link.EntityAlias ?? NextAlias(link.LinkToEntityName, aliases)));
        Content(element, link.Columns, link.LinkCriteria, link.Orders, link.LinkEntities, aliases);
        return element;
    }

    private static string JoinType(JoinOperator join) =>
        join == JoinOperator.Inner ? "inner" : throw Unsupported("join " + join);

    private static string NextAlias(string table, Dictionary<string, int> aliases)
    {
        var number = aliases.GetValueOrDefault(table) + 1;
        aliases[table] = number;
        return table + number.ToString(CultureInfo.InvariantCulture);
    }

    private static XElement? Filter(FilterExpression filter)
    {
        var element = new XElement("filter", new XAttribute("type", filter.FilterOperator == LogicalOperator.Or ? "or" : "and"));
        element.Add(filter.Conditions.Select(Condition));
        element.Add(filter.Filters.Select(Filter).OfType<XElement>());
        return element.HasElements ? element : null;
    }

    private static XElement Condition(ConditionExpression condition)
    {
        if (condition.CompareColumns || !Operators.TryGetValue(condition.Operator, out var name))
        {
            throw Unsupported("operator " + condition.Operator);
        }

        var element = new XElement("condition", new XAttribute("attribute", condition.AttributeName), new XAttribute("operator", name));
        if (condition.EntityName is { } entity)
        {
            element.Add(new XAttribute("entityname", entity));
        }

        var values = condition.Values.Select(Text).ToList();
        if (values.Count == 1 && condition.Operator is not (ConditionOperator.In or ConditionOperator.NotIn))
        {
            element.Add(new XAttribute("value", values[0]));
        }
        else
        {
            element.Add(values.Select(value => new XElement("value", value)));
        }

        return element;
    }

    private static void Flag(XElement fetch, string name, bool value)
    {
        if (value)
        {
            fetch.Add(new XAttribute(name, "true"));
        }
    }

    private static void Optional(XElement fetch, string name, int? value)
    {
        if (value is { } number)
        {
            fetch.Add(new XAttribute(name, number.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static void Paging(XElement fetch, PagingInfo? paging)
    {
        if (paging is null || paging.Count <= 0)
        {
            return;
        }

        Optional(fetch, "count", paging.Count);
        Optional(fetch, "page", Math.Max(paging.PageNumber, 1));
        if (!string.IsNullOrEmpty(paging.PagingCookie))
        {
            fetch.Add(new XAttribute("paging-cookie", paging.PagingCookie));
        }

        if (paging.ReturnTotalRecordCount)
        {
            fetch.Add(new XAttribute("returntotalrecordcount", "true"));
        }
    }

    private static D365Exception Unsupported(string feature) =>
        new(ConnectionErrorKeys.WebApiQueryUnsupported, new TranslationArgument("feature", feature));
}
