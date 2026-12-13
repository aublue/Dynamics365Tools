// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>A form in an unpacked solution.</summary>
/// <param name="Path">The file.</param>
/// <param name="Id">The form id.</param>
/// <param name="Type">The form type: the folder name (<c>main</c>, <c>quickCreate</c>, <c>quick</c>, <c>card</c> ...).</param>
/// <param name="Names">The names by language code.</param>
/// <param name="Form">The form definition.</param>
public sealed record RepositoryForm(string Path, Guid Id, string Type, IReadOnlyDictionary<int, string> Names, FormDocument Form);

/// <summary>
/// The forms of a table in an unpacked solution folder: <c>Entities/&lt;SchemaName&gt;/FormXml/&lt;type&gt;/*.xml</c>
/// (folder names are matched without regard to case), each a <c>forms</c> document with one <c>systemform</c> that
/// holds the <c>formid</c>, the <c>form</c> and the <c>LocalizedNames</c>.
/// </summary>
public static class RepositoryForms
{
    /// <summary>Reads the forms of a table, ordered by type and file name.</summary>
    /// <param name="solutionFolder">The unpacked solution folder.</param>
    /// <param name="table">The table logical name.</param>
    /// <returns>The forms.</returns>
    /// <exception cref="D365Exception">The folder or the table's forms do not exist, or a file is malformed.</exception>
    public static IReadOnlyList<RepositoryForm> Read(string solutionFolder, string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!Directory.Exists(solutionFolder))
        {
            throw new D365Exception(SolutionErrorKeys.FolderNotFound, new TranslationArgument("path", solutionFolder));
        }

        var entities = System.IO.Path.Combine(solutionFolder, "Entities");
        var folder = Directory.Exists(entities)
            ? Directory.EnumerateDirectories(entities).FirstOrDefault(path => string.Equals(System.IO.Path.GetFileName(path), table, StringComparison.OrdinalIgnoreCase))
            : null;
        var forms = folder is null ? null : Directory.EnumerateDirectories(folder).FirstOrDefault(path => string.Equals(System.IO.Path.GetFileName(path), "FormXml", StringComparison.OrdinalIgnoreCase));
        return forms is not null
            ? [.. Directory.EnumerateDirectories(forms).Order(StringComparer.Ordinal).SelectMany(type => Directory.EnumerateFiles(type, "*.xml").Order(StringComparer.Ordinal)).Select(Load)]
            : throw new D365Exception(CustomizingErrorKeys.RepositoryFormsNotFound, new TranslationArgument("table", table), new TranslationArgument("path", solutionFolder));
    }

    /// <summary>Finds a form by id or by a name in any language.</summary>
    /// <param name="forms">The forms of the table.</param>
    /// <param name="form">The id or the name.</param>
    /// <returns>The form.</returns>
    /// <exception cref="D365Exception">No form matches.</exception>
    public static RepositoryForm Find(IReadOnlyList<RepositoryForm> forms, string form)
    {
        // Stryker disable once Statement : the lookups reject null the same way.
        ArgumentNullException.ThrowIfNull(forms);
        var byId = Guid.TryParse(form, out var id) ? forms.FirstOrDefault(candidate => candidate.Id == id) : null;
        return byId
            ?? forms.FirstOrDefault(candidate => candidate.Names.Values.Contains(form, StringComparer.OrdinalIgnoreCase))
            ?? throw new D365Exception(CustomizingErrorKeys.RepositoryFormNotFound, new TranslationArgument("form", form));
    }

    /// <summary>Reads one form file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The form.</returns>
    internal static RepositoryForm Load(string path)
    {
        var form = FormDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        var system = form.Root.Parent;
        return new RepositoryForm(
            path,
            Guid.TryParse((string?)system?.Element("formid"), out var id) ? id : Guid.Empty,
            Directory.GetParent(path)!.Name,
            Names(system),
            form);
    }

    private static SortedDictionary<int, string> Names(System.Xml.Linq.XElement? system)
    {
        var names = new SortedDictionary<int, string>();
        foreach (var name in system?.Element("LocalizedNames")?.Elements() ?? [])
        {
            names[FormXml.Int((string?)name.Attribute("languagecode"))] = (string?)name.Attribute("description") ?? string.Empty;
        }

        return names;
    }
}
