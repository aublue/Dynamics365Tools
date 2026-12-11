// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.WebApi;

/// <summary>A query as FetchXML with the table and the tables behind the link aliases.</summary>
/// <param name="FetchXml">The FetchXML.</param>
/// <param name="Table">The logical name of the queried table.</param>
/// <param name="Aliases">The linked tables by alias.</param>
internal sealed record FetchQuery(string FetchXml, string Table, IReadOnlyDictionary<string, string> Aliases)
{
    /// <summary>Translates any supported query.</summary>
    /// <param name="query">A <see cref="FetchExpression"/>, <see cref="QueryExpression"/> or <see cref="QueryByAttribute"/>.</param>
    /// <returns>The query.</returns>
    /// <exception cref="D365Exception">The query type is not supported (<see cref="ConnectionErrorKeys.WebApiQueryUnsupported"/>).</exception>
    public static FetchQuery From(QueryBase query) => Parse(query switch
    {
        FetchExpression fetch => fetch.Query,
        QueryExpression expression => FetchXmlWriter.Write(expression),
        QueryByAttribute byAttribute => FetchXmlWriter.Write(byAttribute),
        _ => throw new D365Exception(ConnectionErrorKeys.WebApiQueryUnsupported, new TranslationArgument("feature", query?.GetType().Name ?? "null")),
    });

    /// <summary>Reads the table and the link aliases of FetchXML; unaliased links are numbered per table.</summary>
    /// <param name="fetchXml">The FetchXML.</param>
    /// <returns>The query.</returns>
    public static FetchQuery Parse(string fetchXml)
    {
        var entity = XElement.Parse(fetchXml).Element("entity")!;
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var link in entity.Descendants("link-entity"))
        {
            var table = (string)link.Attribute("name")!;
            var number = numbers.GetValueOrDefault(table) + 1;
            numbers[table] = number;
            aliases[(string?)link.Attribute("alias") ?? table + number.ToString(CultureInfo.InvariantCulture)] = table;
        }

        return new FetchQuery(fetchXml, (string)entity.Attribute("name")!, aliases);
    }
}
