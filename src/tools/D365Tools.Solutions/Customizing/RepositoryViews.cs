// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>A system view in an unpacked solution.</summary>
/// <param name="Path">The file.</param>
/// <param name="Id">The view id.</param>
/// <param name="QueryType">The query type.</param>
/// <param name="IsDefault">Whether it is the default view of its type.</param>
/// <param name="IsQuickFind">Whether it is the quick find view.</param>
/// <param name="Names">The names by language code.</param>
/// <param name="Descriptions">The descriptions by language code.</param>
/// <param name="Query">The FetchXML and layout.</param>
public sealed record RepositoryView(
    string Path,
    Guid Id,
    int QueryType,
    bool IsDefault,
    bool IsQuickFind,
    IReadOnlyDictionary<int, string> Names,
    IReadOnlyDictionary<int, string> Descriptions,
    ViewQuery Query);

/// <summary>
/// The system views of a table in an unpacked solution folder: <c>Entities/&lt;SchemaName&gt;/SavedQueries/*.xml</c>
/// (the folder name is matched without regard to case), each a <c>savedqueries</c> document with one
/// <c>savedquery</c> whose <c>fetchxml</c> and <c>layoutxml</c> hold the XML as elements.
/// </summary>
public static class RepositoryViews
{
    /// <summary>Reads the views of a table, ordered by file name.</summary>
    /// <param name="solutionFolder">The unpacked solution folder.</param>
    /// <param name="table">The table logical name.</param>
    /// <returns>The views.</returns>
    /// <exception cref="D365Exception">The folder or the table's views do not exist, or a file is malformed.</exception>
    public static IReadOnlyList<RepositoryView> Read(string solutionFolder, string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!Directory.Exists(solutionFolder))
        {
            throw new D365Exception(SolutionErrorKeys.FolderNotFound, new TranslationArgument("path", solutionFolder));
        }

        var entities = Path.Combine(solutionFolder, "Entities");
        var folder = Directory.Exists(entities)
            ? Directory.EnumerateDirectories(entities).FirstOrDefault(path => string.Equals(Path.GetFileName(path), table, StringComparison.OrdinalIgnoreCase))
            : null;
        var views = folder is null ? null : Path.Combine(folder, "SavedQueries");
        return views is not null && Directory.Exists(views)
            ? [.. Directory.EnumerateFiles(views, "*.xml").Order(StringComparer.Ordinal).Select(Load)]
            : throw new D365Exception(CustomizingErrorKeys.RepositoryViewsNotFound, new TranslationArgument("table", table), new TranslationArgument("path", solutionFolder));
    }

    /// <summary>Finds a view by id or by a name in any language.</summary>
    /// <param name="views">The views of the table.</param>
    /// <param name="view">The id or the name.</param>
    /// <returns>The view.</returns>
    /// <exception cref="D365Exception">No view matches.</exception>
    public static RepositoryView Find(IReadOnlyList<RepositoryView> views, string view)
    {
        ArgumentNullException.ThrowIfNull(views);
        var byId = Guid.TryParse(view, out var id) ? views.FirstOrDefault(candidate => candidate.Id == id) : null;
        return byId
            ?? views.FirstOrDefault(candidate => candidate.Names.Values.Contains(view, StringComparer.OrdinalIgnoreCase))
            ?? throw new D365Exception(CustomizingErrorKeys.RepositoryViewNotFound, new TranslationArgument("view", view));
    }

    /// <summary>Reads one view file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The view.</returns>
    internal static RepositoryView Load(string path)
    {
        var root = RibbonDiff.Load(File.ReadAllText(path, Encoding.UTF8), CustomizingErrorKeys.ViewXmlInvalid);
        var view = root.Element("savedquery") ?? root;
        var query = ViewQuery.Parse(Inner(view, "fetchxml"), Inner(view, "layoutxml"));
        return new RepositoryView(
            path,
            Guid.TryParse((string?)view.Element("savedqueryid"), out var id) ? id : Guid.Empty,
            int.TryParse((string?)view.Element("querytype"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) ? type : ViewQueryTypes.Public,
            Flag(view, "isdefault"),
            Flag(view, "isquickfindquery"),
            Texts(view.Element("LocalizedNames")),
            Texts(view.Element("Descriptions")),
            query);
    }

    private static string Inner(XElement view, string name) =>
        view.Element(name)?.Elements().FirstOrDefault()?.ToString(SaveOptions.DisableFormatting) ?? (string?)view.Element(name) ?? string.Empty;

    private static bool Flag(XElement view, string name) => (string?)view.Element(name) is "1" or "true";

    private static SortedDictionary<int, string> Texts(XElement? labels)
    {
        var texts = new SortedDictionary<int, string>();
        foreach (var label in labels?.Elements() ?? [])
        {
            if (int.TryParse((string?)label.Attribute("languagecode"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var language))
            {
                texts[language] = (string?)label.Attribute("description") ?? string.Empty;
            }
        }

        return texts;
    }
}
