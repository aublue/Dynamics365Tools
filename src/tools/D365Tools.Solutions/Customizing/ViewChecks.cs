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
/// Checks that the FetchXML and the layout of a view fit together and, with a schema, the table's metadata: every grid
/// column is fetched (columns of linked tables as <c>alias.attribute</c>), the row id is the fetched primary key,
/// operators are known and get the right number of values, only quick find views have the quick find filter with the
/// search placeholder, and with metadata the type code, the jump column and the primary key are right and every
/// column exists, can be read and, in the grid, can be shown.
/// </summary>
public static class ViewChecks
{
    /// <summary>The search placeholder of quick find conditions.</summary>
    public const string SearchPlaceholder = "{0}";

    private const string Condition = "condition";
    private const string ColumnArgument = "column";
    private const string TableArgument = "table";

    /// <summary>Checks a view.</summary>
    /// <param name="query">The query.</param>
    /// <param name="table">The table the view belongs to.</param>
    /// <param name="queryType">The query type.</param>
    /// <param name="schema">The metadata, or null to check the structure only (offline).</param>
    /// <exception cref="D365Exception">The first problem found.</exception>
    public static void Check(ViewQuery query, string table, int queryType, ViewSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!string.Equals(query.Table, table, StringComparison.OrdinalIgnoreCase))
        {
            throw new D365Exception(CustomizingErrorKeys.ViewTableMismatch, new TranslationArgument(TableArgument, query.Table), new TranslationArgument("expected", table));
        }

        CheckLayout(query);
        CheckConditions(query);
        CheckQuickFind(query, queryType);
        if (schema is not null)
        {
            new MetadataCheck(query, schema).Run();
        }
    }

    private static void CheckLayout(ViewQuery query)
    {
        var fetched = query.Fetched();
        var rowId = query.Layout.RowId ?? string.Empty;
        if (!query.Entity.Elements("attribute").Any(attribute => string.Equals(ViewQuery.AttributeName(attribute), rowId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new D365Exception(CustomizingErrorKeys.ViewRowIdNotFetched, new TranslationArgument(ColumnArgument, rowId));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in query.Shape().Columns)
        {
            CheckCell(column, fetched, seen);
        }
    }

    private static void CheckCell(ViewColumn column, HashSet<string> fetched, HashSet<string> seen)
    {
        var name = new TranslationArgument(ColumnArgument, column.Name);
        if (!seen.Add(column.Name))
        {
            throw new D365Exception(CustomizingErrorKeys.ViewColumnDuplicate, name);
        }

        if (column.Width <= 0)
        {
            throw new D365Exception(CustomizingErrorKeys.ViewColumnWidthInvalid, name);
        }

        if (!fetched.Contains(column.Name))
        {
            throw new D365Exception(CustomizingErrorKeys.ViewColumnNotFetched, name);
        }
    }

    private static void CheckConditions(ViewQuery query)
    {
        var aliases = new HashSet<string>(query.LinkElements.Select(ViewQuery.Alias), StringComparer.OrdinalIgnoreCase);
        foreach (var condition in query.Entity.Descendants(Condition))
        {
            var name = (string?)condition.Attribute("operator") ?? string.Empty;
            var values = condition.Attribute("value") is null ? condition.Elements("value").Count() : 1;
            if (!ViewOperators.IsKnown(name))
            {
                throw new D365Exception(CustomizingErrorKeys.ViewOperatorUnknown, new TranslationArgument("operator", name));
            }

            if (!ViewOperators.Accepts(name, values))
            {
                throw new D365Exception(CustomizingErrorKeys.ViewOperatorValues, new TranslationArgument("operator", name), new TranslationArgument(ColumnArgument, (string?)condition.Attribute("attribute")));
            }

            if ((string?)condition.Attribute("entityname") is { } alias && !aliases.Contains(alias))
            {
                throw new D365Exception(CustomizingErrorKeys.ViewAliasUnknown, new TranslationArgument("alias", alias));
            }
        }
    }

    private static void CheckQuickFind(ViewQuery query, int queryType)
    {
        var placeholder = new TranslationArgument("placeholder", SearchPlaceholder);
        var quickFind = query.Entity.Elements("filter").Where(filter => (string?)filter.Attribute("isquickfindfields") is "1" or "true").ToList();
        var searching = query.Entity.Descendants(Condition).Where(IsSearch).ToList();
        if (queryType != ViewQueryTypes.QuickFind)
        {
            if (quickFind.Count > 0 || searching.Count > 0)
            {
                throw new D365Exception(CustomizingErrorKeys.ViewQuickFindNotAllowed, placeholder);
            }

            return;
        }

        var valid = quickFind.Count == 1 && quickFind[0].Elements(Condition).Any() && quickFind[0].Elements(Condition).All(IsSearch)
            && searching.All(condition => condition.Parent == quickFind[0]);
        if (!valid)
        {
            throw new D365Exception(CustomizingErrorKeys.ViewQuickFindMissing, placeholder);
        }
    }

    private static bool IsSearch(XElement condition) =>
        (string?)condition.Attribute("value") == SearchPlaceholder || condition.Elements("value").Any(value => value.Value == SearchPlaceholder);

    /// <summary>The checks against the metadata.</summary>
    private sealed class MetadataCheck
    {
        private readonly ViewQuery _query;
        private readonly ViewSchema _schema;
        private readonly ViewTable _root;
        private readonly Dictionary<string, ViewTable> _aliases = new(StringComparer.OrdinalIgnoreCase);

        public MetadataCheck(ViewQuery query, ViewSchema schema)
        {
            _query = query;
            _schema = schema;
            _root = TableOf(query.Table);
        }

        public void Run()
        {
            CheckLayout();
            CheckTable(_query.Entity, _root);
            foreach (var link in _query.LinkElements)
            {
                var table = TableOf((string?)link.Attribute("name") ?? string.Empty);
                _aliases[ViewQuery.Alias(link)] = table;
                Column(table, (string?)link.Attribute("from") ?? string.Empty, grid: false);
                Column(Owner(link.Parent!), (string?)link.Attribute("to") ?? string.Empty, grid: false);
                CheckTable(link, table);
            }

            CheckAliased();
        }

        private void CheckAliased()
        {
            foreach (var condition in _query.Entity.Descendants(Condition).Where(condition => condition.Attribute("entityname") is not null))
            {
                Column(_aliases[(string)condition.Attribute("entityname")!], (string?)condition.Attribute("attribute") ?? string.Empty, grid: false);
            }

            foreach (var column in _query.Shape().Columns)
            {
                var (alias, name) = ViewQuery.SplitColumn(column.Name);
                Column(alias is null ? _root : _aliases[alias], name, grid: true);
            }
        }

        private void CheckLayout()
        {
            var layout = _query.Layout;
            // Solution exports leave the type code out because it differs between organizations.
            if (layout.ObjectTypeCode is not null)
            {
                Expect(layout.ObjectTypeCode, _root.ObjectTypeCode.ToString(CultureInfo.InvariantCulture), CustomizingErrorKeys.ViewObjectTypeMismatch);
            }

            Expect(layout.RowId, _root.PrimaryId, CustomizingErrorKeys.ViewRowIdMismatch);
            if (_root.PrimaryName is { } primaryName)
            {
                Expect(layout.Jump, primaryName, CustomizingErrorKeys.ViewJumpMismatch);
            }
        }

        private static void Expect(string? value, string expected, TranslationKey key)
        {
            if (!string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new D365Exception(key, new TranslationArgument("value", value), new TranslationArgument("expected", expected));
            }
        }

        // The attributes, orders and own conditions of the entity or one link-entity.
        private static void CheckTable(XElement element, ViewTable table)
        {
            var names = element.Elements("attribute").Select(ViewQuery.AttributeName)
                .Concat(element.Elements("order").Select(order => (string?)order.Attribute("attribute") ?? string.Empty))
                .Concat(OwnConditions(element).Select(condition => (string?)condition.Attribute("attribute") ?? string.Empty));
            foreach (var name in names)
            {
                Column(table, name, grid: false);
            }
        }

        private static IEnumerable<XElement> OwnConditions(XElement element) =>
            element.Elements("filter").SelectMany(filter => filter.DescendantsAndSelf("filter")).SelectMany(filter => filter.Elements(Condition))
                .Where(condition => condition.Attribute("entityname") is null);

        private ViewTable Owner(XElement element) =>
            element.Name.LocalName == "entity" ? _root : _aliases[ViewQuery.Alias(element)];

        private ViewTable TableOf(string name) =>
            _schema.Table(name) ?? throw new D365Exception(CustomizingErrorKeys.ViewTableUnknown, new TranslationArgument(TableArgument, name));

        private static void Column(ViewTable table, string name, bool grid)
        {
            var arguments = new[] { new TranslationArgument(TableArgument, table.Name), new TranslationArgument(ColumnArgument, name) };
            if (!table.Attributes.TryGetValue(name, out var attribute))
            {
                throw new D365Exception(CustomizingErrorKeys.ViewColumnUnknown, arguments);
            }

            if (!attribute.ValidForRead)
            {
                throw new D365Exception(CustomizingErrorKeys.ViewColumnNotReadable, arguments);
            }

            if (grid && !attribute.ValidForGrid)
            {
                throw new D365Exception(CustomizingErrorKeys.ViewColumnNotForGrid, arguments);
            }
        }
    }
}
