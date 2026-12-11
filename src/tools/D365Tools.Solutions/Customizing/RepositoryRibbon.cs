// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Text;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// The ribbon of a table in an unpacked solution folder in the repository: <c>Entities/&lt;SchemaName&gt;/RibbonDiff.xml</c>,
/// next to the table's <c>Entity.xml</c> (the folder name is matched without regard to case).
/// </summary>
public static class RepositoryRibbon
{
    private const string FileName = "RibbonDiff.xml";

    /// <summary>Returns the path of a table's ribbon file.</summary>
    /// <param name="solutionFolder">The unpacked solution folder.</param>
    /// <param name="table">The table logical name.</param>
    /// <returns>The path.</returns>
    /// <exception cref="D365Exception">The folder or the table's ribbon file does not exist.</exception>
    public static string PathOf(string solutionFolder, string table)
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
        var file = folder is null ? null : Path.Combine(folder, FileName);
        return file is not null && File.Exists(file)
            ? file
            : throw new D365Exception(CustomizingErrorKeys.RepositoryTableNotFound, new TranslationArgument("table", table), new TranslationArgument("path", solutionFolder));
    }

    /// <summary>Reads and checks a table's ribbon.</summary>
    /// <param name="solutionFolder">The unpacked solution folder.</param>
    /// <param name="table">The table logical name.</param>
    /// <returns>The ribbon diff.</returns>
    public static RibbonDiff Read(string solutionFolder, string table) =>
        RibbonDiff.Parse(File.ReadAllText(PathOf(solutionFolder, table), Encoding.UTF8));

    /// <summary>
    /// Replaces a table's ribbon with a checked diff, written as the normalized form of the solution source
    /// (UTF-8 with byte order mark, LF line endings, attributes ordered).
    /// </summary>
    /// <param name="solutionFolder">The unpacked solution folder.</param>
    /// <param name="table">The table logical name.</param>
    /// <param name="ribbon">The ribbon diff.</param>
    /// <param name="check">Whether to only report if the file would change.</param>
    /// <returns>The path of the file and whether it was or would be changed.</returns>
    public static RibbonWrite Write(string solutionFolder, string table, RibbonDiff ribbon, bool check = false)
    {
        ArgumentNullException.ThrowIfNull(ribbon);
        var path = PathOf(solutionFolder, table);
        var bytes = XmlNormalizer.Normalize(Encoding.UTF8.GetBytes(ribbon.ToXml()), path);
        var changed = !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        if (!check)
        {
            File.WriteAllBytes(path, bytes);
        }

        return new RibbonWrite(path, changed);
    }
}

/// <summary>The outcome of <see cref="RepositoryRibbon.Write"/>.</summary>
/// <param name="Path">The ribbon file.</param>
/// <param name="Changed">Whether the file was or would be changed.</param>
public sealed record RibbonWrite(string Path, bool Changed);
