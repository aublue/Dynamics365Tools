// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Keeps the metadata index of one profile and environment in the cache directory
/// (<c>$XDG_CACHE_HOME/d365tools/mcp-metadata/&lt;hash&gt;.json</c>), readable by the user only. The file holds
/// names, display names and column types, never record data. A missing, unreadable or outdated file is ignored;
/// failing to write it never fails a call.
/// </summary>
internal sealed class MetadataDiskStore
{
    /// <summary>The version of the file format; files of other versions are ignored.</summary>
    public const int FormatVersion = 1;

    /// <summary>The folder below the cache directory.</summary>
    public const string FolderName = "mcp-metadata";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public MetadataDiskStore(string cacheDirectory, string profileName, Uri environmentUrl)
    {
        ArgumentNullException.ThrowIfNull(profileName);
        ArgumentNullException.ThrowIfNull(environmentUrl);
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(profileName + "\n" + environmentUrl.AbsoluteUri)));
        FilePath = Path.Combine(cacheDirectory, FolderName, key[..32] + ".json");
    }

    /// <summary>Gets the path of the cache file.</summary>
    public string FilePath { get; }

    /// <summary>Reads the stored index.</summary>
    /// <returns>The index, or null when there is no usable file.</returns>
    public MetadataIndex? Read()
    {
        try
        {
            var stored = JsonSerializer.Deserialize<StoredIndex>(File.ReadAllText(FilePath), Options);
            if (stored?.FormatVersion == FormatVersion)
            {
                return new MetadataIndex(stored.Tables, stored.VersionStamp);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing or unreadable file is the same as no file.
        }

        return null;
    }

    /// <summary>Stores the index, replacing the file atomically.</summary>
    /// <param name="index">The index.</param>
    public void Write(MetadataIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        var temporary = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(stream.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }

                JsonSerializer.Serialize(stream, new StoredIndex(FormatVersion, index.VersionStamp, index.Tables), Options);
            }

            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The disk cache is an optimization; the next process loads the index again.
        }
    }

    private sealed record StoredIndex(int FormatVersion, string? VersionStamp, IReadOnlyList<TableInfo> Tables);
}
