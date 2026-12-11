// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// The ids of the merged (effective) ribbon of a table, as the environment returns it compressed from
/// <c>RetrieveEntityRibbon</c>: a zip with one XML entry.
/// </summary>
/// <param name="Commands">The command ids, ordered.</param>
/// <param name="Rules">The display and enable rule ids, ordered.</param>
public sealed record MergedRibbon(IReadOnlySet<string> Commands, IReadOnlySet<string> Rules)
{
    /// <summary>Reads the compressed ribbon.</summary>
    /// <param name="compressed">The zip.</param>
    /// <returns>The ids.</returns>
    /// <exception cref="D365Exception">The zip has no entry or the XML is not well-formed.</exception>
    public static MergedRibbon Read(byte[] compressed)
    {
        var root = RibbonDiff.Load(Entry(compressed));
        var commands = Ids(root.Descendants("CommandDefinition"));
        var rules = Ids(root.Descendants("RuleDefinitions").Elements().SelectMany(group => group.Elements()));
        return new MergedRibbon(commands, rules);
    }

    private static string Entry(byte[] compressed)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(compressed), ZipArchiveMode.Read);
            var entry = archive.Entries.FirstOrDefault() ?? throw Invalid();
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }
        catch (InvalidDataException)
        {
            throw Invalid();
        }
    }

    private static D365Exception Invalid() => new(CustomizingErrorKeys.SolutionZipInvalid, new TranslationArgument("part", "RibbonXml"));

    private static SortedSet<string> Ids(IEnumerable<XElement> elements) =>
        new(elements.Select(element => (string?)element.Attribute("Id")).OfType<string>(), StringComparer.Ordinal);
}
