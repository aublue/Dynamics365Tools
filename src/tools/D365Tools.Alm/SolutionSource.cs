// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;

namespace D365Tools.Alm;

/// <summary>Reads facts from unpacked solution source.</summary>
public static class SolutionSource
{
    /// <summary>Reads the unique name from <c>Other/Solution.xml</c>.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <returns>The unique name.</returns>
    /// <exception cref="D365Exception">The manifest is missing or has no unique name.</exception>
    public static string ReadUniqueName(string folder)
    {
        var path = Path.Combine(folder, "Other", "Solution.xml");
        if (!File.Exists(path))
        {
            throw new D365Exception(SolutionErrorKeys.ManifestNotFound, new TranslationArgument("path", path));
        }

        var name = XDocument.Load(path).Root?.Element("SolutionManifest")?.Element("UniqueName")?.Value.Trim();
        return string.IsNullOrEmpty(name)
            ? throw new D365Exception(AlmErrorKeys.UniqueNameMissing, new TranslationArgument("path", path))
            : name;
    }
}
