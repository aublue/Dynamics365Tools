// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using D365Tools.ConfigData.Schema;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Files;

/// <summary>What happens to a record of the deletion list.</summary>
internal enum DeletionAction
{
    /// <summary>The record is set inactive.</summary>
    Deactivate,

    /// <summary>The record is deleted.</summary>
    Delete,
}

/// <summary>A resolved entry of the deletion list.</summary>
/// <param name="Table">The table.</param>
/// <param name="Id">The record id.</param>
/// <param name="Action">The action.</param>
internal sealed record Deletion(SchemaTable Table, Guid Id, DeletionAction Action);

/// <summary>
/// Reads the versioned deletion list (<c>deletions.json</c>, <c>schemas/configdata-deletions.schema.json</c>): records
/// by table and id that an import deactivates or, where named, deletes.
/// </summary>
internal static class DeletionList
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Reads and checks the deletion list against the schema.</summary>
    /// <param name="text">The file text; <see langword="null"/> for none.</param>
    /// <param name="path">The path, for errors.</param>
    /// <param name="schema">The schema.</param>
    /// <returns>The entries, without duplicates.</returns>
    /// <exception cref="D365Exception">The list is not valid.</exception>
    public static IReadOnlyList<Deletion> Parse(string? text, string path, ResolvedSchema schema)
    {
        if (text is null)
        {
            return [];
        }

        var file = Deserialize(text, path);
        return file.Deletions.Select(entry => Resolve(entry, schema)).Distinct().ToList();
    }

    private static D365Exception Invalid(string path, string detail) =>
        new(ConfigDataErrorKeys.DeletionsInvalid, new TranslationArgument("path", path), new TranslationArgument("detail", detail));

    private static DeletionFile Deserialize(string text, string path)
    {
        try
        {
            var file = JsonSerializer.Deserialize<DeletionFile>(text, Options) ?? throw Invalid(path, "null");
            return file.FormatVersion == 1 ? file : throw Invalid(path, "formatVersion " + file.FormatVersion);
        }
        catch (JsonException exception)
        {
            throw Invalid(path, exception.Message);
        }
    }

    private static Deletion Resolve(DeletionEntry entry, ResolvedSchema schema)
    {
        var table = schema.Table(entry.Table) ?? throw new D365Exception(ConfigDataErrorKeys.DeletionTableUnknown, new TranslationArgument("table", entry.Table));
        var action = entry.Action ?? (table.State is null ? DeletionAction.Delete : DeletionAction.Deactivate);
        return action == DeletionAction.Deactivate && table.State is null
            ? throw new D365Exception(ConfigDataErrorKeys.DeletionNotDeactivatable, new TranslationArgument("table", table.Name))
            : new Deletion(table, entry.Id, action);
    }

    private sealed record DeletionFile
    {
        [JsonPropertyName("$schema")]
        public string? Schema { get; init; }

        public required int FormatVersion { get; init; }

        public required IReadOnlyList<DeletionEntry> Deletions { get; init; }
    }

    private sealed record DeletionEntry
    {
        public required string Table { get; init; }

        public required Guid Id { get; init; }

        public DeletionAction? Action { get; init; }

        public string? Note { get; init; }
    }
}
