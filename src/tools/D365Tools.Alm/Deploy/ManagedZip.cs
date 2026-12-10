// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm.Deploy;

/// <summary>Reads the manifest of a solution zip and accepts managed solutions only.</summary>
internal static class ManagedZip
{
    /// <summary>Returns the unique name of a managed solution zip.</summary>
    /// <param name="zip">The zip file.</param>
    /// <returns>The unique name.</returns>
    /// <exception cref="D365Exception">The file is missing, not a zip, has no manifest or is unmanaged (<see cref="AlmErrorKeys.NotManaged"/>).</exception>
    public static string ReadUniqueName(string zip)
    {
        var manifest = ReadManifest(zip);
        return (string?)manifest?.Element("Managed") == "1" && manifest.Element("UniqueName") is { } name ? name.Value : throw NotManaged(zip);
    }

    private static XElement? ReadManifest(string zip)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zip);
            var entry = archive.GetEntry("solution.xml");
            if (entry is null)
            {
                return null;
            }

            using var stream = entry.Open();
            return XDocument.Load(stream).Root?.Element("SolutionManifest");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or XmlException or UnauthorizedAccessException)
        // Stryker disable once Block : without the block the method also ends with null, so the caller refuses the zip either way.
        {
            return null;
        }
    }

    private static D365Exception NotManaged(string zip) => new(AlmErrorKeys.NotManaged, new TranslationArgument("path", zip));
}
