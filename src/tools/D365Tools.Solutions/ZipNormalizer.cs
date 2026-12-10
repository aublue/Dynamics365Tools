// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>
/// Makes a solution zip byte-reproducible: every entry gets the same modification time (1980-01-01, the
/// earliest zip time), entries are ordered (by name, ordinal, with <c>[Content_Types].xml</c> last as pac writes it) and the
/// entry attributes are fixed. Entry content is unchanged. The output is stable for one .NET runtime; a
/// different zlib build may compress differently.
/// </summary>
public static class ZipNormalizer
{
    /// <summary>The name of the OPC content types entry; it goes last, as in pac output.</summary>
    public const string ContentTypesEntry = "[Content_Types].xml";

    /// <summary>The fixed modification time of all entries.</summary>
    public static readonly DateTimeOffset FixedTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const int FileAttributes = unchecked((int)0x81A40000);

    /// <summary>Normalizes the bytes of a zip.</summary>
    /// <param name="zip">The zip content.</param>
    /// <param name="path">The path shown in errors.</param>
    /// <returns>The normalized zip.</returns>
    /// <exception cref="D365Exception">The content is not a zip archive.</exception>
    public static byte[] Normalize(byte[] zip, string path)
    {
        try
        {
            using var source = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            using var target = new MemoryStream();
            using (var output = new ZipArchive(target, ZipArchiveMode.Create))
            {
                foreach (var entry in source.Entries.OrderBy(entry => entry.FullName == ContentTypesEntry ? 1 : 0).ThenBy(entry => entry.FullName, StringComparer.Ordinal))
                {
                    Copy(entry, output);
                }
            }

            return target.ToArray();
        }
        catch (InvalidDataException)
        {
            throw new D365Exception(SolutionErrorKeys.ZipInvalid, new TranslationArgument("path", path));
        }
    }

    /// <summary>Normalizes a zip file in place.</summary>
    /// <param name="path">The zip file.</param>
    /// <param name="checkOnly">Only report; write nothing.</param>
    /// <returns><see langword="true"/> when the file was or would be changed.</returns>
    /// <exception cref="D365Exception">The file is missing or not a zip archive.</exception>
    public static bool NormalizeFile(string path, bool checkOnly)
    {
        if (!File.Exists(path))
        {
            throw new D365Exception(SolutionErrorKeys.FileNotFound, new TranslationArgument("path", path));
        }

        var original = File.ReadAllBytes(path);
        var normalized = Normalize(original, path);
        var differs = !original.AsSpan().SequenceEqual(normalized);
        if (differs && !checkOnly)
        {
            File.WriteAllBytes(path, normalized);
        }

        return differs;
    }

    private static void Copy(ZipArchiveEntry entry, ZipArchive output)
    {
        var copy = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
        copy.LastWriteTime = FixedTime;
        copy.ExternalAttributes = FileAttributes;
        using var from = entry.Open();
        using var to = copy.Open();
        from.CopyTo(to);
    }
}
