// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;

namespace D365Tools.Mcp.Queries;

/// <summary>
/// A FetchXML query that passed the access policy: one root entity, allowed tables only, no denied column in
/// attributes, conditions, orders or joins, no <c>all-attributes</c>, and at least one column of the root table.
/// <see cref="Render"/> applies the row limit and the paging position.
/// </summary>
internal sealed class FetchQuery
{
    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };

    private readonly XElement _fetch;

    private FetchQuery(XElement fetch, string table)
    {
        _fetch = fetch;
        Table = table;
    }

    /// <summary>Gets the logical name of the root table.</summary>
    public string Table { get; }

    /// <summary>Gets the checked <c>fetch</c> element; read it, never change it.</summary>
    public XElement Definition => _fetch;

    /// <summary>Gets a value indicating whether the query has a <c>top</c> limit (which excludes paging).</summary>
    public bool HasTop => _fetch.Attribute("top") is not null;

    /// <summary>Parses and checks a query.</summary>
    /// <param name="fetchXml">The FetchXML.</param>
    /// <param name="access">The access policy.</param>
    /// <returns>The query.</returns>
    /// <exception cref="D365Exception">The FetchXML is invalid or violates the access policy.</exception>
    public static FetchQuery Parse(string fetchXml, AccessPolicy access)
    {
        ArgumentNullException.ThrowIfNull(access);
        var fetch = Load(fetchXml);
        var entities = fetch.Elements("entity").ToList();
        if (fetch.Name.LocalName != "fetch" || entities.Count != 1)
        {
            throw new D365Exception(McpErrorKeys.FetchXmlInvalid);
        }

        var root = entities[0];
        var table = NameOf(root);
        new PolicyWalk(access, fetch).Check();
        if (!root.Elements("attribute").Any())
        {
            throw new D365Exception(McpErrorKeys.ColumnsRequired);
        }

        return new FetchQuery(fetch, table);
    }

    /// <summary>Renders the query for one page.</summary>
    /// <param name="rowLimit">The maximum rows of the call.</param>
    /// <param name="cursor">The paging position; ignored for queries with <c>top</c>.</param>
    /// <returns>The FetchXML and the page size that was applied.</returns>
    public (string FetchXml, int PageSize) Render(int rowLimit, PagingCursor? cursor)
    {
        var fetch = new XElement(_fetch);
        foreach (var name in new[] { "count", "page", "paging-cookie" })
        {
            fetch.Attribute(name)?.Remove();
        }

        return HasTop ? RenderTop(fetch, rowLimit) : RenderPage(fetch, rowLimit, cursor);
    }

    private (string FetchXml, int PageSize) RenderTop(XElement fetch, int rowLimit)
    {
        var top = Math.Min(ReadNumber(_fetch, "top"), rowLimit);
        fetch.SetAttributeValue("top", top);
        return (fetch.ToString(SaveOptions.DisableFormatting), top);
    }

    private (string FetchXml, int PageSize) RenderPage(XElement fetch, int rowLimit, PagingCursor? cursor)
    {
        var pageSize = cursor?.PageSize ?? Math.Min(ReadNumber(_fetch, "count", rowLimit), rowLimit);
        fetch.SetAttributeValue("count", pageSize);
        fetch.SetAttributeValue("page", cursor?.Page ?? 1);
        fetch.SetAttributeValue("paging-cookie", cursor?.Cookie);
        return (fetch.ToString(SaveOptions.DisableFormatting), pageSize);
    }

    internal static string NameOf(XElement element)
    {
        var name = element.Attribute("name")?.Value;
        return string.IsNullOrWhiteSpace(name) ? throw new D365Exception(McpErrorKeys.FetchXmlInvalid) : name;
    }

    private static XElement Load(string fetchXml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(fetchXml), ReaderSettings);
            return XElement.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new D365Exception(new D365Error(McpErrorKeys.FetchXmlInvalid), exception);
        }
    }

    private static int ReadNumber(XElement fetch, string name, int fallback = 0)
    {
        var text = fetch.Attribute(name)?.Value;
        if (text is null)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : throw new D365Exception(McpErrorKeys.FetchXmlInvalid);
    }

    /// <summary>Checks every element of the query against the access policy.</summary>
    private sealed class PolicyWalk
    {
        private readonly AccessPolicy _access;
        private readonly XElement _fetch;
        private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);

        public PolicyWalk(AccessPolicy access, XElement fetch)
        {
            _access = access;
            _fetch = fetch;
        }

        public void Check()
        {
            foreach (var link in _fetch.Descendants("link-entity"))
            {
                var alias = link.Attribute("alias")?.Value;
                if (alias is not null)
                {
                    _aliases[alias] = NameOf(link);
                }
            }

            foreach (var element in _fetch.Descendants())
            {
                CheckElement(element);
            }
        }

        private void CheckElement(XElement element)
        {
            switch (element.Name.LocalName)
            {
                case "all-attributes":
                    throw new D365Exception(McpErrorKeys.AllColumnsNotAllowed);
                case "entity":
                    _access.EnsureTable(NameOf(element));
                    break;
                case "link-entity":
                    CheckLink(element);
                    break;
                case "attribute":
                    _access.EnsureColumn(TableOf(element), NameOf(element));
                    break;
                case "order" or "condition":
                    CheckColumnReference(element);
                    break;
            }
        }

        private void CheckLink(XElement link)
        {
            var table = NameOf(link);
            _access.EnsureTable(table);
            EnsureOptionalColumn(table, link.Attribute("from")?.Value);
            EnsureOptionalColumn(TableOf(link), link.Attribute("to")?.Value);
        }

        private void CheckColumnReference(XElement element)
        {
            var alias = element.Attribute("entityname")?.Value;
            var table = alias is not null && _aliases.TryGetValue(alias, out var aliased) ? aliased : TableOf(element);
            EnsureOptionalColumn(table, element.Attribute("attribute")?.Value);
        }

        private void EnsureOptionalColumn(string table, string? column)
        {
            if (column is not null)
            {
                _access.EnsureColumn(table, column);
            }
        }

        // The nearest enclosing entity or link-entity.
        private static string TableOf(XElement element) =>
            NameOf(element.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName is "entity" or "link-entity")
                ?? throw new D365Exception(McpErrorKeys.FetchXmlInvalid));
    }
}
