// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// The FetchXML and layout XML of a system view, read into a structured <see cref="ViewShape"/> and changed section by
/// section with a <see cref="ViewSpec"/>. Instances are immutable: <see cref="Apply"/> returns a new query. Parsing only
/// checks the structure (well-formed, <c>fetch</c> with one <c>entity</c>, <c>grid</c> with a <c>row</c>);
/// <see cref="ViewChecks"/> checks the rest.
/// </summary>
public sealed class ViewQuery
{
    private const string Attribute = "attribute";
    private const string Condition = "condition";
    private const string Filter = "filter";
    private const string LinkEntity = "link-entity";
    private const string Order = "order";
    private const string Cell = "cell";
    private const string Name = "name";

    private static readonly string[] ChildOrder = [Attribute, Order, Filter, LinkEntity];

    private ViewQuery(XElement fetch, XElement grid)
    {
        FetchRoot = fetch;
        Grid = grid;
    }

    /// <summary>Gets the view's table (the name of the fetch entity).</summary>
    public string Table => (string)Entity.Attribute(Name)!;

    /// <summary>Gets the view's table and the linked tables, distinct.</summary>
    public IReadOnlyList<string> Tables =>
        [.. LinkElements.Select(link => (string?)link.Attribute(Name) ?? string.Empty).Prepend(Table).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Gets the FetchXML without formatting.</summary>
    public string FetchXml => FetchRoot.ToString(SaveOptions.DisableFormatting);

    /// <summary>Gets the layout XML without formatting.</summary>
    public string LayoutXml => Grid.ToString(SaveOptions.DisableFormatting);

    /// <summary>Gets the grid settings.</summary>
    public ViewLayout Layout => new((string?)Grid.Attribute("object"), (string?)Grid.Attribute("jump"), (string?)Row.Attribute("id"));

    /// <summary>Gets the root <c>fetch</c> element.</summary>
    internal XElement FetchRoot { get; }

    /// <summary>Gets the <c>entity</c> element.</summary>
    internal XElement Entity => FetchRoot.Element("entity")!;

    /// <summary>Gets the <c>grid</c> element.</summary>
    internal XElement Grid { get; }

    /// <summary>Gets the <c>row</c> element.</summary>
    internal XElement Row => Grid.Element("row")!;

    /// <summary>Gets the link-entities at any depth.</summary>
    internal IEnumerable<XElement> LinkElements => Entity.Descendants(LinkEntity);

    /// <summary>Parses the two XML texts of a view.</summary>
    /// <param name="fetchXml">The FetchXML.</param>
    /// <param name="layoutXml">The layout XML.</param>
    /// <returns>The query.</returns>
    /// <exception cref="D365Exception">Malformed XML or a wrong structure.</exception>
    public static ViewQuery Parse(string fetchXml, string layoutXml)
    {
        var fetch = Compact(RibbonDiff.Load(fetchXml, CustomizingErrorKeys.ViewXmlInvalid));
        if (fetch.Name.LocalName != "fetch" || fetch.Elements("entity").Count() != 1 || fetch.Element("entity")!.Attribute(Name) is null)
        {
            throw new D365Exception(CustomizingErrorKeys.ViewFetchInvalid);
        }

        var grid = Compact(RibbonDiff.Load(layoutXml, CustomizingErrorKeys.ViewXmlInvalid));
        return grid.Name.LocalName == "grid" && grid.Element("row") is not null
            ? new ViewQuery(fetch, grid)
            : throw new D365Exception(CustomizingErrorKeys.ViewLayoutInvalid);
    }

    /// <summary>The starting point of a new view: the primary key fetched, no columns.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The query.</returns>
    public static ViewQuery Empty(ViewTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var fetch = new XElement(
            "fetch",
            new XAttribute("version", "1.0"),
            new XAttribute("mapping", "logical"),
            new XElement("entity", new XAttribute(Name, table.Name), AttributeElement(table.PrimaryId)));
        var grid = new XElement(
            "grid",
            new XAttribute(Name, "resultset"),
            new XAttribute("object", table.ObjectTypeCode.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("jump", table.PrimaryName ?? table.PrimaryId),
            new XAttribute("select", "1"),
            new XAttribute("icon", "1"),
            new XAttribute("preview", "1"),
            new XElement("row", new XAttribute(Name, "result"), new XAttribute("id", table.PrimaryId)));
        return new ViewQuery(fetch, grid);
    }

    /// <summary>Reads the structured content.</summary>
    /// <returns>The shape.</returns>
    public ViewShape Shape() => new(
        [.. Row.Elements(Cell).Select(cell => new ViewColumn((string?)cell.Attribute(Name) ?? string.Empty, Width(cell)))],
        [.. Entity.Elements(Order).Select(order => new ViewSort((string?)order.Attribute(Attribute) ?? string.Empty, IsTrue(order.Attribute("descending"))))],
        RootFilter(Entity),
        [.. Entity.Elements(LinkEntity).Select(ReadLink)]);

    /// <summary>Applies a structured change: links first, then columns (whose fetched attributes follow), sort and filter.</summary>
    /// <param name="spec">The change.</param>
    /// <returns>The changed query.</returns>
    /// <exception cref="D365Exception">A column names an alias that no linked table has.</exception>
    public ViewQuery Apply(ViewSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var copy = new ViewQuery(new XElement(FetchRoot), new XElement(Grid));
        copy.Replace(LinkEntity, spec.Links?.Select(LinkElement));
        copy.Replace(Order, spec.Sort?.Select(OrderElement));
        copy.Replace(Filter, spec.ReplacesFilter ? (spec.Filter is null ? [] : [FilterElement(spec.Filter)]) : null);
        if (spec.Columns is not null)
        {
            copy.SetColumns(spec.Columns);
        }

        copy.SortChildren();
        return copy;
    }

    /// <summary>The fetched columns: root attributes by name and attributes of linked tables as <c>alias.attribute</c>.</summary>
    /// <returns>The names.</returns>
    internal HashSet<string> Fetched()
    {
        var names = new HashSet<string>(Entity.Elements(Attribute).Select(AttributeName), StringComparer.OrdinalIgnoreCase);
        foreach (var link in LinkElements)
        {
            names.UnionWith(link.Elements(Attribute).Select(attribute => Alias(link) + "." + AttributeName(attribute)));
        }

        return names;
    }

    /// <summary>The alias of a link-entity, or its table name when it has none.</summary>
    /// <param name="link">The link-entity.</param>
    /// <returns>The alias.</returns>
    internal static string Alias(XElement link) => (string?)link.Attribute("alias") ?? (string?)link.Attribute(Name) ?? string.Empty;

    /// <summary>Splits a column name written as <c>alias.column</c>; a plain name has no alias.</summary>
    /// <param name="column">The column name.</param>
    /// <returns>The alias, or null, and the column.</returns>
    internal static (string? Alias, string Name) SplitColumn(string column)
    {
        var dot = column.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? (null, column) : (column[..dot], column[(dot + 1)..]);
    }

    /// <summary>The name of an attribute element.</summary>
    /// <param name="attribute">The element.</param>
    /// <returns>The name.</returns>
    internal static string AttributeName(XElement attribute) => (string?)attribute.Attribute(Name) ?? string.Empty;

    // Indentation between elements is dropped, so that changed views are written without stray whitespace.
    private static XElement Compact(XElement root)
    {
        root.DescendantNodes().OfType<XText>().Where(text => string.IsNullOrWhiteSpace(text.Value) && text.Parent!.HasElements).ToList().ForEach(text => text.Remove());
        return root;
    }

    private static XElement AttributeElement(string name) => new(Attribute, new XAttribute(Name, name));

    private static int Width(XElement cell) =>
        int.TryParse((string?)cell.Attribute("width"), NumberStyles.None, CultureInfo.InvariantCulture, out var width) ? width : 0;

    private static bool IsTrue(XAttribute? attribute) => attribute?.Value is "true" or "1";

    private static ViewFilter? RootFilter(XElement parent)
    {
        var filters = parent.Elements(Filter).Select(ReadFilter).ToList();
        return filters.Count switch
        {
            0 => null,
            1 => filters[0],
            _ => new ViewFilter("and", [], filters),
        };
    }

    private static ViewFilter ReadFilter(XElement filter) =>
        new((string?)filter.Attribute("type") ?? "and", [.. filter.Elements(Condition).Select(ReadCondition)], [.. filter.Elements(Filter).Select(ReadFilter)])
        {
            QuickFind = IsTrue(filter.Attribute("isquickfindfields")),
        };

    private static ViewCondition ReadCondition(XElement condition)
    {
        var column = (string?)condition.Attribute(Attribute) ?? string.Empty;
        var table = (string?)condition.Attribute("entityname");
        var values = condition.Attribute("value") is { } value ? [value.Value] : condition.Elements("value").Select(item => item.Value).ToList();
        return new ViewCondition(table is null ? column : table + "." + column, (string?)condition.Attribute("operator") ?? string.Empty, values);
    }

    private static ViewLink ReadLink(XElement link) =>
        new(Alias(link), (string?)link.Attribute(Name) ?? string.Empty, (string?)link.Attribute("from") ?? string.Empty, (string?)link.Attribute("to") ?? string.Empty, (string?)link.Attribute("link-type") ?? "inner")
        {
            Filter = RootFilter(link),
            Links = [.. link.Elements(LinkEntity).Select(ReadLink)],
        };

    private static XElement LinkElement(ViewLink link) => new(
        LinkEntity,
        new XAttribute(Name, link.Table),
        new XAttribute("from", link.From),
        new XAttribute("to", link.To),
        new XAttribute("visible", "false"),
        new XAttribute("link-type", link.LinkType),
        new XAttribute("alias", link.Alias),
        link.Filter is null ? null : FilterElement(link.Filter),
        link.Links.Select(LinkElement));

    private static XElement OrderElement(ViewSort sort) =>
        new(Order, new XAttribute(Attribute, sort.Column), new XAttribute("descending", sort.Descending ? "true" : "false"));

    private static XElement FilterElement(ViewFilter filter) => new(
        Filter,
        new XAttribute("type", filter.Type),
        filter.QuickFind ? new XAttribute("isquickfindfields", "1") : null,
        filter.Conditions.Select(ConditionElement),
        filter.Filters.Select(FilterElement));

    private static XElement ConditionElement(ViewCondition condition)
    {
        var (alias, name) = SplitColumn(condition.Column);
        var element = new XElement(Condition);
        if (alias is not null)
        {
            element.Add(new XAttribute("entityname", alias));
        }

        element.Add(new XAttribute(Attribute, name), new XAttribute("operator", condition.Operator));
        if (condition.Values.Count == 1 && !ViewOperators.IsList(condition.Operator))
        {
            element.Add(new XAttribute("value", condition.Values[0]));
            return element;
        }

        element.Add(condition.Values.Select(value => new XElement("value", value)));
        return element;
    }

    private void Replace(string name, IEnumerable<XElement>? elements)
    {
        if (elements is null)
        {
            return;
        }

        Entity.Elements(name).Remove();
        Entity.Add(elements);
    }

    private void SetColumns(IReadOnlyList<ViewColumn> columns)
    {
        Row.Elements(Cell).Remove();
        Row.Add(columns.Select(column => new XElement(Cell, new XAttribute(Name, column.Name), new XAttribute("width", column.Width.ToString(CultureInfo.InvariantCulture)))));
        var rowId = (string?)Row.Attribute("id");
        Entity.Elements(Attribute).Where(attribute => !string.Equals(AttributeName(attribute), rowId, StringComparison.OrdinalIgnoreCase)).Remove();
        var links = LinkElements.ToList();
        links.ForEach(link => link.Elements(Attribute).Remove());
        foreach (var column in columns.Select(column => column.Name).Where(name => !string.Equals(name, rowId, StringComparison.OrdinalIgnoreCase)))
        {
            AddFetched(column, links);
        }
    }

    private void AddFetched(string column, List<XElement> links)
    {
        var (alias, name) = SplitColumn(column);
        if (alias is null)
        {
            Entity.Add(AttributeElement(name));
            return;
        }

        var link = links.FirstOrDefault(candidate => string.Equals(Alias(candidate), alias, StringComparison.OrdinalIgnoreCase))
            ?? throw new D365Exception(CustomizingErrorKeys.ViewAliasUnknown, new TranslationArgument("alias", alias));
        link.Add(AttributeElement(name));
    }

    // Attributes, orders, filters and links in the order the view designer writes them; other children stay in place after them.
    private void SortChildren()
    {
        // Stryker disable once Linq : each parent is sorted on its own, so the order of the parents does not matter.
        foreach (var parent in LinkElements.Prepend(Entity).ToList())
        {
            var children = parent.Elements().ToList();
            parent.Elements().Remove();
            parent.Add(children.OrderBy(child => Rank(child.Name.LocalName)));
        }
    }

    private static int Rank(string name)
    {
        var index = Array.IndexOf(ChildOrder, name);
        return index < 0 ? ChildOrder.Length : index;
    }
}
