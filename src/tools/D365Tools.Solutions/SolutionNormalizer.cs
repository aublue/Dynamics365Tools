// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>The outcome of normalizing a solution folder.</summary>
/// <param name="FilesChecked">The number of XML files looked at.</param>
/// <param name="Changed">The folder-relative paths (with <c>/</c>) of the files that were or would be changed, ordered.</param>
public sealed record NormalizeResult(int FilesChecked, IReadOnlyList<string> Changed);

/// <summary>Normalizes every XML file of an unpacked solution folder.</summary>
public static class SolutionNormalizer
{
    /// <summary>Normalizes the folder.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="checkOnly">Only report; write nothing.</param>
    /// <returns>The result.</returns>
    /// <exception cref="D365Exception">The folder is missing or a file cannot be normalized.</exception>
    public static NormalizeResult Normalize(string folder, bool checkOnly)
    {
        if (!Directory.Exists(folder))
        {
            throw new D365Exception(SolutionErrorKeys.FolderNotFound, new TranslationArgument("path", folder));
        }

        var files = Directory.EnumerateFiles(folder, "*.xml", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
            .Select(file => (Full: file, Relative: Path.GetRelativePath(folder, file).Replace('\\', '/')))
            .OrderBy(file => file.Relative, System.StringComparer.Ordinal)
            .ToList();
        var changed = files.Where(file => Process(file.Full, file.Relative, checkOnly)).Select(file => file.Relative).ToList();
        return new NormalizeResult(files.Count, changed);
    }

    private static bool Process(string full, string relative, bool checkOnly)
    {
        var original = File.ReadAllBytes(full);
        var normalized = XmlNormalizer.Normalize(original, relative);
        var differs = !original.AsSpan().SequenceEqual(normalized);
        if (differs && !checkOnly)
        {
            File.WriteAllBytes(full, normalized);
        }

        return differs;
    }
}
