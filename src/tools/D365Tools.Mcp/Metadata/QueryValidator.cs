// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Mcp.Queries;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Checks a query against the metadata index before it runs: every table and column must exist, and filter
/// operators and values must fit the column type. Unknown names come back with the closest known names. Only
/// names the access policy allows are suggested.
/// </summary>
internal sealed class QueryValidator
{
    /// <summary>The error argument that carries the comma-separated suggestions.</summary>
    public const string SuggestionsArgument = "suggestions";

    private readonly MetadataIndex _index;
    private readonly AccessPolicy _access;

    public QueryValidator(MetadataIndex index, AccessPolicy access)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _access = access ?? throw new ArgumentNullException(nameof(access));
    }

    /// <summary>Returns a table or throws with suggestions.</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The table.</returns>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.TableUnknown"/> or its variant with suggestions.</exception>
    public TableInfo Table(string name) => _index.Table(name) ?? throw UnknownTable(name);

    /// <summary>Returns a column or throws with suggestions.</summary>
    /// <param name="table">The table.</param>
    /// <param name="name">The logical name of the column.</param>
    /// <returns>The column.</returns>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.ColumnUnknown"/> or its variant with suggestions.</exception>
    public ColumnInfo Column(TableInfo table, string name) => table.Column(name) ?? throw UnknownColumn(table, name);

    /// <summary>
    /// Checks a FetchXML query that already passed the access policy. The root table is checked through its
    /// columns, which the policy check requires.
    /// </summary>
    /// <param name="fetch">The <c>fetch</c> element.</param>
    /// <exception cref="D365Exception">The first problem found.</exception>
    public void Validate(XElement fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in fetch.Descendants("link-entity"))
        {
            if (link.Attribute("alias")?.Value is { } alias)
            {
                aliases[alias] = FetchQuery.NameOf(link);
            }
        }

        foreach (var element in fetch.Descendants())
        {
            Check(element, aliases);
        }
    }

    private void Check(XElement element, Dictionary<string, string> aliases)
    {
        switch (element.Name.LocalName)
        {
            case "link-entity":
                CheckLink(element);
                break;
            case "attribute":
                Column(Table(TableOf(element)), FetchQuery.NameOf(element));
                break;
            case "order":
                OptionalColumn(element, aliases);
                break;
            case "condition":
                CheckCondition(element, aliases);
                break;
        }
    }

    private void CheckLink(XElement link)
    {
        var table = Table(FetchQuery.NameOf(link));
        OptionalColumn(table, link.Attribute("from")?.Value);
        OptionalColumn(Table(TableOf(link)), link.Attribute("to")?.Value);
    }

    private void CheckCondition(XElement condition, Dictionary<string, string> aliases)
    {
        var column = OptionalColumn(condition, aliases);
        var fetchOperator = condition.Attribute("operator")?.Value;
        if (column is null || fetchOperator is null)
        {
            return;
        }

        var kind = ColumnTypes.KindOf(column.Type);
        if (!ColumnTypes.OperatorFits(fetchOperator, kind))
        {
            throw new D365Exception(
                McpErrorKeys.OperatorTypeMismatch,
                new TranslationArgument("operator", fetchOperator),
                new TranslationArgument("column", column.Name),
                new TranslationArgument("type", column.Type));
        }

        if (ColumnTypes.ChecksValues(fetchOperator) && !Values(condition).All(value => ColumnTypes.ValueFits(value, kind)))
        {
            throw new D365Exception(
                McpErrorKeys.ValueTypeMismatch,
                new TranslationArgument("column", column.Name),
                new TranslationArgument("type", column.Type));
        }
    }

    private ColumnInfo? OptionalColumn(XElement element, Dictionary<string, string> aliases)
    {
        var alias = element.Attribute("entityname")?.Value;
        var table = alias is not null && aliases.TryGetValue(alias, out var aliased) ? aliased : TableOf(element);
        return OptionalColumn(Table(table), element.Attribute("attribute")?.Value);
    }

    private ColumnInfo? OptionalColumn(TableInfo table, string? column) => column is null ? null : Column(table, column);

    private static IEnumerable<string> Values(XElement condition) =>
        condition.Attribute("value") is { } value ? [value.Value] : condition.Elements("value").Select(element => element.Value);

    // The nearest enclosing entity or link-entity; the access policy check guarantees there is one.
    // Stryker disable once Linq: equivalent, First and FirstOrDefault only differ when there is no enclosing entity.
    private static string TableOf(XElement element) =>
        FetchQuery.NameOf(element.Ancestors().First(ancestor => ancestor.Name.LocalName is "entity" or "link-entity"));

    private D365Exception UnknownTable(string name)
    {
        var suggestions = NameMatcher.Suggest(name, _index.Tables.Select(table => table.Name).Where(_access.IsTableAllowed));
        return suggestions.Count == 0
            ? new D365Exception(McpErrorKeys.TableUnknown, new TranslationArgument("table", name))
            : new D365Exception(
                McpErrorKeys.TableUnknownWithSuggestions,
                new TranslationArgument("table", name),
                new TranslationArgument(SuggestionsArgument, string.Join(", ", suggestions)));
    }

    private D365Exception UnknownColumn(TableInfo table, string name)
    {
        var allowed = table.Columns.Select(column => column.Name).Where(column => !_access.IsColumnDenied(table.Name, column));
        var suggestions = NameMatcher.Suggest(name, allowed);
        return suggestions.Count == 0
            ? new D365Exception(McpErrorKeys.ColumnUnknown, new TranslationArgument("table", table.Name), new TranslationArgument("column", name))
            : new D365Exception(
                McpErrorKeys.ColumnUnknownWithSuggestions,
                new TranslationArgument("table", table.Name),
                new TranslationArgument("column", name),
                new TranslationArgument(SuggestionsArgument, string.Join(", ", suggestions)));
    }
}
