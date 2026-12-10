// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.IO;
using D365Tools.Generators.Metadata.Rules;

namespace D365Tools.Generators.Metadata;

/// <summary>
/// Reads the configured part of a metadata snapshot: one file per configured table, the global choices and the
/// configured custom APIs. Files of tables that are not configured are never opened.
/// </summary>
public sealed class SnapshotReader
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private static readonly ISnapshotRule[] Rules =
    [
        new NameFormatRule(),
        new DuplicateRule(),
        new TableReferenceRule(),
        new AttributeShapeRule(),
        new CustomApiRule(),
        new FormatVersionRule(),
        new FormRule(),
    ];

    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the reader.</summary>
    /// <param name="fileSystem">The file system.</param>
    public SnapshotReader(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Reads and validates the snapshot of a configuration.</summary>
    /// <param name="root">The configuration directory.</param>
    /// <param name="config">The early-bound settings.</param>
    /// <param name="diagnostics">Receives the problems found.</param>
    /// <returns>The snapshot, or <see langword="null"/> when there are problems.</returns>
    public MetadataSnapshot? Read(string root, EarlyBoundConfig config, ICollection<Diagnostic> diagnostics)
    {
        var folder = RelativePath.Normalize(root, config.Snapshot);
        var found = new List<Diagnostic>();
        var tables = config.Tables
            .Order(StringComparer.Ordinal)
            .Select(name => ReadTable(root, folder, name, found))
            .OfType<TableMetadata>()
            .ToArray();
        var optionSets = ReadFile<OptionSetFile>(root, RelativePath.Combine(folder, MetadataSnapshot.OptionSetsFileName), "optionSets", found);
        var customApis = ReadCustomApis(root, folder, config.CustomApis, found);
        if (found.Count == 0)
        {
            var snapshot = new MetadataSnapshot(
                folder,
                tables,
                (optionSets?.OptionSets ?? []).OrderBy(optionSet => optionSet.Name, StringComparer.Ordinal).ToArray(),
                customApis);
            found.AddRange(Rules.SelectMany(rule => rule.Check(snapshot)));
            if (found.Count == 0)
            {
                return snapshot;
            }
        }

        foreach (var diagnostic in found)
        {
            diagnostics.Add(diagnostic);
        }

        return null;
    }

    private TableMetadata? ReadTable(string root, string folder, string name, List<Diagnostic> found)
    {
        var file = RelativePath.Combine(folder, MetadataSnapshot.TableFileName(name));
        if (!_fileSystem.FileExists(RelativePath.Resolve(root, file)))
        {
            found.Add(new Diagnostic(DiagnosticCodes.MetadataFileMissing, $"The snapshot has no file for the configured table \"{name}\".", file));
            return null;
        }

        var table = ReadFile<TableMetadata>(root, file, "table", found);
        if (table is not null && table.LogicalName != name)
        {
            found.Add(new Diagnostic(DiagnosticCodes.MetadataInvalid, $"The file describes the table \"{table.LogicalName}\"; the file name must be the logical name.", file));
            return null;
        }

        return table;
    }

    private CustomApiMetadata[] ReadCustomApis(string root, string folder, IReadOnlyList<string> names, List<Diagnostic> found)
    {
        var file = RelativePath.Combine(folder, MetadataSnapshot.CustomApisFileName);
        var content = ReadFile<CustomApiFile>(root, file, "customApis", found);
        var known = content?.CustomApis ?? [];
        var missing = names.Where(name => known.All(api => api.UniqueName != name)).ToArray();
        if (content is not null || !_fileSystem.FileExists(RelativePath.Resolve(root, file)))
        {
            found.AddRange(missing.Select(name =>
                new Diagnostic(DiagnosticCodes.MetadataUnknownReference, $"The snapshot has no custom API \"{name}\", which the configuration lists.", file)));
        }

        return known
            .Where(api => names.Contains(api.UniqueName, StringComparer.Ordinal))
            .OrderBy(api => api.UniqueName, StringComparer.Ordinal)
            .ToArray();
    }

    private T? ReadFile<T>(string root, string file, string kind, List<Diagnostic> found)
        where T : SnapshotFile
    {
        var path = RelativePath.Resolve(root, file);
        var content = _fileSystem.FileExists(path) ? Deserialize<T>(_fileSystem.ReadAllText(path), file, found) : null;
        if (content is null)
        {
            return null;
        }

        if (content.FormatVersion is < MetadataSnapshot.MinimumFormatVersion or > MetadataSnapshot.CurrentFormatVersion)
        {
            found.Add(new Diagnostic(
                DiagnosticCodes.MetadataUnsupportedVersion,
                $"Snapshot format version {content.FormatVersion} is not supported; this generator reads versions {MetadataSnapshot.MinimumFormatVersion} to {MetadataSnapshot.CurrentFormatVersion}.",
                file));
            return null;
        }

        if (content.Kind != kind)
        {
            found.Add(new Diagnostic(DiagnosticCodes.MetadataInvalid, $"The file has kind \"{content.Kind}\"; expected \"{kind}\".", file));
            return null;
        }

        return content;
    }

    private static T? Deserialize<T>(string json, string file, List<Diagnostic> found)
        where T : SnapshotFile
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("The file must contain a JSON object.");
        }
        catch (JsonException exception)
        {
            found.Add(new Diagnostic(DiagnosticCodes.MetadataInvalidJson, exception.Message, file));
            return null;
        }
    }
}
