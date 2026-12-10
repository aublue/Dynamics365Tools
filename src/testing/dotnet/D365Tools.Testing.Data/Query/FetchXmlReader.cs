// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>Reads the supported FetchXml subset into a <see cref="QueryExpression"/>, the one model the engine runs.</summary>
internal static class FetchXmlReader
{
    private static readonly Dictionary<string, ConditionOperator> Operators = new(StringComparer.Ordinal)
    {
        ["eq"] = ConditionOperator.Equal,
        ["ne"] = ConditionOperator.NotEqual,
        ["neq"] = ConditionOperator.NotEqual,
        ["null"] = ConditionOperator.Null,
        ["not-null"] = ConditionOperator.NotNull,
        ["in"] = ConditionOperator.In,
        ["like"] = ConditionOperator.Like,
        ["gt"] = ConditionOperator.GreaterThan,
        ["ge"] = ConditionOperator.GreaterEqual,
        ["lt"] = ConditionOperator.LessThan,
        ["le"] = ConditionOperator.LessEqual,
        ["between"] = ConditionOperator.Between,
    };

    private static readonly Dictionary<string, JoinOperator> JoinTypes = new(StringComparer.Ordinal)
    {
        ["inner"] = JoinOperator.Inner,
        ["outer"] = JoinOperator.LeftOuter,
    };

    private static readonly Dictionary<string, Action<XElement, Node>> NodeChildren = new(StringComparer.Ordinal)
    {
        ["attribute"] = (element, node) => node.Columns.AddColumn(Required(element, "name")),
        ["all-attributes"] = (_, node) => node.Columns.AllColumns = true,
        ["order"] = (element, node) => node.Orders.Add(new OrderExpression(
            Required(element, "attribute"), IsTrue(element, "descending") ? OrderType.Descending : OrderType.Ascending)),
        ["filter"] = (element, node) => node.Filter.AddFilter(ReadFilter(element)),
        ["link-entity"] = (element, node) => node.Links.Add(ReadLink(element, node.Table)),
    };

    public static QueryExpression Read(string fetchXml)
    {
        var fetch = XElement.Parse(fetchXml);
        RequireName(fetch, "fetch");
        Require(!IsTrue(fetch, "aggregate"), "Aggregate FetchXml");
        var children = fetch.Elements().ToList();
        Require(children.Count == 1, "FetchXml without exactly one <entity> element");
        var entity = children[0];
        RequireName(entity, "entity");
        var query = new QueryExpression(Required(entity, "name"))
        {
            ColumnSet = new ColumnSet(),
            Distinct = IsTrue(fetch, "distinct"),
            TopCount = Number(fetch, "top"),
        };
        query.PageInfo.Count = Number(fetch, "count") ?? 0;
        query.PageInfo.PageNumber = Number(fetch, "page") ?? 1;
        query.PageInfo.PagingCookie = (string?)fetch.Attribute("paging-cookie");
        query.PageInfo.ReturnTotalRecordCount = IsTrue(fetch, "returntotalrecordcount");
        ReadChildren(entity, new Node(query.EntityName, query.ColumnSet, query.Criteria, query.Orders, query.LinkEntities));
        return query;
    }

    private static LinkEntity ReadLink(XElement element, string parentTable)
    {
        var linkType = (string?)element.Attribute("link-type") ?? "inner";
        Require(JoinTypes.ContainsKey(linkType), "Link type '" + linkType + "'");
        var link = new LinkEntity(parentTable, Required(element, "name"), Required(element, "to"), Required(element, "from"), JoinTypes[linkType])
        {
            EntityAlias = (string?)element.Attribute("alias"),
            Columns = new ColumnSet(),
        };
        ReadChildren(element, new Node(link.LinkToEntityName, link.Columns, link.LinkCriteria, link.Orders, link.LinkEntities));
        return link;
    }

    private static FilterExpression ReadFilter(XElement element)
    {
        var filter = new FilterExpression((string?)element.Attribute("type") == "or" ? LogicalOperator.Or : LogicalOperator.And);
        foreach (var child in element.Elements())
        {
            if (child.Name.LocalName == "condition")
            {
                filter.AddCondition(ReadCondition(child));
            }
            else
            {
                RequireName(child, "filter");
                filter.AddFilter(ReadFilter(child));
            }
        }

        return filter;
    }

    private static ConditionExpression ReadCondition(XElement element)
    {
        var name = Required(element, "operator");
        Require(Operators.ContainsKey(name), "FetchXml operator '" + name + "' (supported: " + string.Join(", ", Operators.Keys) + ")");
        var single = (string?)element.Attribute("value");
        var values = single is null ? element.Elements().Select(value => (object)value.Value).ToArray() : [single];
        return new ConditionExpression(Required(element, "attribute"), Operators[name], values)
        {
            EntityName = (string?)element.Attribute("entityname"),
        };
    }

    private static void ReadChildren(XElement element, Node node)
    {
        foreach (var child in element.Elements())
        {
            Require(NodeChildren.ContainsKey(child.Name.LocalName), "FetchXml element <" + child.Name.LocalName + ">");
            NodeChildren[child.Name.LocalName](child, node);
        }
    }

    private static string Required(XElement element, string attribute)
    {
        return (string?)element.Attribute(attribute)
            ?? throw Faults.InvalidArgument(Faults.Format("FetchXml element <{0}> needs the attribute '{1}'.", element.Name.LocalName, attribute));
    }

    private static int? Number(XElement element, string attribute)
    {
        var text = (string?)element.Attribute(attribute);
        return text is null ? null : int.Parse(text, CultureInfo.InvariantCulture);
    }

    private static bool IsTrue(XElement element, string attribute)
    {
        var text = (string?)element.Attribute(attribute);
        return text == "true" || text == "1";
    }

    private static void RequireName(XElement element, string name)
    {
        Require(element.Name.LocalName == name, "FetchXml element <" + element.Name.LocalName + ">");
    }

    private static void Require(bool supported, string feature)
    {
        if (!supported)
        {
            throw QuerySupport.NotSupported(feature);
        }
    }

    private sealed record Node(
        string Table, ColumnSet Columns, FilterExpression Filter, DataCollection<OrderExpression> Orders, DataCollection<LinkEntity> Links);
}
