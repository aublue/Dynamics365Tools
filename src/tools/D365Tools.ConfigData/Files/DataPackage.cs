// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Files;

/// <summary>The files of a data package as read.</summary>
/// <param name="SchemaText">The schema text.</param>
/// <param name="SchemaPath">Where the schema came from, for errors.</param>
/// <param name="DataText">The data file text; <see langword="null"/> when there is none.</param>
/// <param name="DataPath">Where the data file is or would be, for errors.</param>
/// <param name="DeletionsText">The deletion list text; <see langword="null"/> when there is none.</param>
/// <param name="DeletionsPath">Where the deletion list came from, for errors.</param>
internal sealed record PackageFiles(string SchemaText, string SchemaPath, string? DataText, string DataPath, string? DeletionsText, string DeletionsPath);

/// <summary>
/// Reads and writes configuration data as a folder (<c>data_schema.xml</c>, <c>data.xml</c> and optionally
/// <c>deletions.json</c>; the repository layout) or as a Configuration Migration zip (<c>[Content_Types].xml</c>,
/// <c>data.xml</c>, <c>data_schema.xml</c>). Zips are written with fixed entry times so that the same data gives the
/// same bytes.
/// </summary>
internal static class DataPackage
{
    /// <summary>The schema file name.</summary>
    public const string SchemaEntry = "data_schema.xml";

    /// <summary>The data file name.</summary>
    public const string DataEntry = "data.xml";

    /// <summary>The content types entry of a zip.</summary>
    public const string ContentTypesEntry = "[Content_Types].xml";

    /// <summary>The deletion list file name in a folder.</summary>
    public const string DeletionsFile = "deletions.json";

    /// <summary>The content of the content types entry.</summary>
    public const string ContentTypes =
        """<?xml version="1.0" encoding="utf-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/octet-stream" /></Types>""";

    private static readonly DateTimeOffset EntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Gets a value indicating whether a path names a zip.</summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether the path ends with <c>.zip</c>.</returns>
    public static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the files of a package.</summary>
    /// <param name="source">The package.</param>
    /// <param name="requireData">Whether a missing data file is an error.</param>
    /// <returns>The files.</returns>
    /// <exception cref="D365Exception">A required file is missing or the zip cannot be read.</exception>
    public static PackageFiles Read(DataSource source, bool requireData)
    {
        var entries = IsZip(source.Data) ? ReadZip(source.Data) : null;
        var schemaPath = source.Schema ?? Path.Combine(source.Data, SchemaEntry);
        var dataPath = Path.Combine(source.Data, DataEntry);
        var deletionsPath = source.Deletions ?? Path.Combine(source.Data, DeletionsFile);
        return new PackageFiles(
            ReadSchema(source, entries, schemaPath),
            schemaPath,
            ReadData(source, entries, dataPath, requireData),
            dataPath,
            ReadDeletions(source, deletionsPath),
            deletionsPath);
    }

    /// <summary>Reads the data file a package target already has, to tell whether writing changes it.</summary>
    /// <param name="target">The folder or zip.</param>
    /// <returns>The data text, or <see langword="null"/>.</returns>
    public static string? ExistingData(string target) =>
        IsZip(target) ? ReadZip(target).GetValueOrDefault(DataEntry) : ReadFile(Path.Combine(target, DataEntry));

    /// <summary>Writes a package: a zip gets all entries, a folder gets the data file and optionally the schema.</summary>
    /// <param name="target">The folder or zip.</param>
    /// <param name="data">The data file text.</param>
    /// <param name="schema">The schema text.</param>
    /// <param name="withSchema">Whether a folder also gets the schema; zips always do.</param>
    public static void Write(string target, string data, string schema, bool withSchema)
    {
        if (IsZip(target))
        {
            WriteZip(target, schema, data);
            return;
        }

        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, DataEntry), data, Utf8);
        if (withSchema)
        {
            File.WriteAllText(Path.Combine(target, SchemaEntry), schema, Utf8);
        }
    }

    private static D365Exception EntryMissing(string path, string entry) =>
        new(ConfigDataErrorKeys.PackageEntryMissing, new TranslationArgument("path", path), new TranslationArgument("entry", entry));

    private static string? ReadFile(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    private static string ReadSchema(DataSource source, Dictionary<string, string>? entries, string path) =>
        source.Schema is null && entries is not null
            ? entries.GetValueOrDefault(SchemaEntry) ?? throw EntryMissing(source.Data, SchemaEntry)
            : ReadFile(path) ?? throw new D365Exception(ConfigDataErrorKeys.SchemaFileMissing, new TranslationArgument("path", path));

    private static string? ReadData(DataSource source, Dictionary<string, string>? entries, string path, bool required)
    {
        var data = entries is null ? ReadFile(path) : entries.GetValueOrDefault(DataEntry);
        if (required && data is null)
        {
            throw entries is null ? new D365Exception(ConfigDataErrorKeys.DataFileMissing, new TranslationArgument("path", path)) : EntryMissing(source.Data, DataEntry);
        }

        return data;
    }

    private static string? ReadDeletions(DataSource source, string path)
    {
        var deletions = ReadFile(path);
        return source.Deletions is not null && deletions is null
            ? throw new D365Exception(ConfigDataErrorKeys.DataFileMissing, new TranslationArgument("path", source.Deletions))
            : deletions;
    }

    private static Dictionary<string, string> ReadZip(string path)
    {
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                using var reader = new StreamReader(entry.Open(), Utf8, detectEncodingFromByteOrderMarks: true);
                entries[entry.FullName] = reader.ReadToEnd();
            }

            return entries;
        }
        catch (InvalidDataException exception)
        {
            throw new D365Exception(ConfigDataErrorKeys.DataInvalid, new TranslationArgument("path", path), new TranslationArgument("detail", exception.Message));
        }
    }

    private static void WriteZip(string path, string schema, string data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        AddEntry(zip, ContentTypesEntry, ContentTypes);
        AddEntry(zip, DataEntry, data);
        AddEntry(zip, SchemaEntry, schema);
    }

    private static void AddEntry(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = EntryTime;
        using var writer = new StreamWriter(entry.Open(), Utf8);
        writer.Write(text);
    }
}
