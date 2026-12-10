// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Generators.Metadata;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Metadata from a local snapshot folder in the format of the generators (<c>tables/&lt;name&gt;.json</c>,
/// <c>optionsets.json</c>). No roundtrips. Choice columns that use a global choice get its values resolved.
/// </summary>
internal sealed class SnapshotMetadataSource : IMetadataSource
{
    /// <summary>The language of labels (English, United States); other labels are a fallback.</summary>
    public const int Language = 1033;

    private const string TablesFolder = "tables";

    private readonly string _folder;

    public SnapshotMetadataSource(string folder)
    {
        _folder = Path.GetFullPath(folder ?? throw new ArgumentNullException(nameof(folder)));
    }

    public Task<IndexLoad> LoadIndexAsync(IDataverseReader reader, MetadataIndex? previous, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_folder, TablesFolder);
        if (!Directory.Exists(directory))
        {
            throw Invalid(directory);
        }

        var choices = ReadChoices();
        var tables = Directory.EnumerateFiles(directory, "*.json")
            .Select(file => Map(Read<TableMetadata>(file, "table"), choices))
            .ToList();
        return Task.FromResult(new IndexLoad(new MetadataIndex(tables, null), null));
    }

    public Task<TableInfo> LoadTableAsync(IDataverseReader reader, string table, CancellationToken cancellationToken)
    {
        var file = Path.Combine(_folder, MetadataSnapshot.TableFileName(table.ToLowerInvariant()));
        return Task.FromResult(Map(Read<TableMetadata>(file, "table"), ReadChoices()));
    }

    public Task<ChoiceSetInfo?> LoadChoiceSetAsync(IDataverseReader reader, string name, CancellationToken cancellationToken) =>
        Task.FromResult(ReadChoices().GetValueOrDefault(name));

    private Dictionary<string, ChoiceSetInfo> ReadChoices()
    {
        var file = Path.Combine(_folder, MetadataSnapshot.OptionSetsFileName);
        var sets = File.Exists(file) ? Read<OptionSetFile>(file, "optionSets").OptionSets : [];
        return sets.ToDictionary(
            set => set.Name,
            set => new ChoiceSetInfo(set.Name, MetadataNames.Label(set.DisplayName, Language), Options(set.Options)),
            StringComparer.OrdinalIgnoreCase);
    }

    private static T Read<T>(string file, string kind)
        where T : SnapshotFile
    {
        try
        {
            var content = JsonSerializer.Deserialize<T>(File.ReadAllText(file), SnapshotReader.Options);
            return content is not null && content.FormatVersion is >= MetadataSnapshot.MinimumFormatVersion and <= MetadataSnapshot.CurrentFormatVersion && content.Kind == kind
                ? content
                : throw Invalid(file);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new D365Exception(new D365Error(McpErrorKeys.MetadataSnapshotInvalid, new TranslationArgument("path", file)), exception);
        }
    }

    private static D365Exception Invalid(string path) =>
        new(McpErrorKeys.MetadataSnapshotInvalid, new TranslationArgument("path", path));

    private static TableInfo Map(TableMetadata table, Dictionary<string, ChoiceSetInfo> choices) => new()
    {
        Name = table.LogicalName,
        DisplayName = MetadataNames.Label(table.DisplayName, Language),
        EntitySet = table.EntitySetName,
        PrimaryId = table.PrimaryIdAttribute,
        PrimaryName = table.PrimaryNameAttribute,
        Columns = [.. table.Attributes.Select(column => Map(column, choices)).OrderBy(column => column.Name, StringComparer.Ordinal)],
        Keys = [.. table.Keys.Select(key => new KeyInfo(key.LogicalName, key.Attributes))],
        Relationships = Relationships(table),
    };

    private static ColumnInfo Map(AttributeMetadata column, Dictionary<string, ChoiceSetInfo> choices) => new()
    {
        Name = column.LogicalName,
        Type = MetadataNames.Json(column.Type),
        DisplayName = MetadataNames.Label(column.DisplayName, Language),
        Required = column.RequiredLevel == RequiredLevel.None ? null : MetadataNames.Json(column.RequiredLevel),
        ReadOnly = !column.IsValidForCreate && !column.IsValidForUpdate,
        NoCreate = !column.IsValidForCreate,
        NoUpdate = !column.IsValidForUpdate,
        Targets = column.Targets,
        OptionSet = column.OptionSet,
        Options = column.Options is { } local ? Options(local) : GlobalOptions(column.OptionSet, choices),
    };

    private static IReadOnlyList<ChoiceOption>? GlobalOptions(string? name, Dictionary<string, ChoiceSetInfo> choices) =>
        name is not null && choices.TryGetValue(name, out var set) ? set.Options : null;

    private static ChoiceOption[] Options(IEnumerable<OptionMetadata> options) =>
        [.. options.Select(option => new ChoiceOption(option.Value, MetadataNames.Label(option.Labels, Language)))];

    private static RelationshipInfo[] Relationships(TableMetadata table) =>
    [
        .. table.OneToMany.Select(one => new RelationshipInfo(one.SchemaName, RelationshipKinds.OneToMany, one.ReferencingTable, one.ReferencingAttribute)),
        .. table.ManyToOne.Select(many => new RelationshipInfo(many.SchemaName, RelationshipKinds.ManyToOne, many.ReferencedTable, many.ReferencingAttribute)),
        .. table.ManyToMany.Select(many => new RelationshipInfo(many.SchemaName, RelationshipKinds.ManyToMany, many.OtherTable, null)),
    ];
}

/// <summary>The relationship kinds of <see cref="RelationshipInfo.Kind"/>.</summary>
internal static class RelationshipKinds
{
    public const string OneToMany = "oneToMany";
    public const string ManyToOne = "manyToOne";
    public const string ManyToMany = "manyToMany";
}
