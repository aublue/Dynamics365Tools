// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Maps SDK metadata (<see cref="EntityMetadata"/>, <see cref="AttributeMetadata"/>, <see cref="OptionSetMetadata"/>)
/// to the compact model. Type names follow the snapshot format; types the snapshot format does not know keep their
/// Dataverse name in camel case. Missing values (a delta response only carries what changed) stay null.
/// </summary>
internal static class LiveMetadataMapper
{
    private static readonly Dictionary<AttributeTypeCode, string> TypeNames = new()
    {
        [AttributeTypeCode.String] = "string",
        [AttributeTypeCode.Memo] = "memo",
        [AttributeTypeCode.Integer] = "integer",
        [AttributeTypeCode.BigInt] = "bigInt",
        [AttributeTypeCode.Decimal] = "decimal",
        [AttributeTypeCode.Double] = "double",
        [AttributeTypeCode.Money] = "money",
        [AttributeTypeCode.Boolean] = "boolean",
        [AttributeTypeCode.DateTime] = "dateTime",
        [AttributeTypeCode.Lookup] = "lookup",
        [AttributeTypeCode.Customer] = "customer",
        [AttributeTypeCode.Owner] = "owner",
        [AttributeTypeCode.Picklist] = "picklist",
        [AttributeTypeCode.State] = "state",
        [AttributeTypeCode.Status] = "status",
        [AttributeTypeCode.Uniqueidentifier] = "uniqueIdentifier",
    };

    // Virtual columns are told apart by their type name.
    private static readonly Dictionary<string, string> VirtualTypeNames = new(StringComparer.Ordinal)
    {
        ["MultiSelectPicklistType"] = "multiSelect",
        ["ImageType"] = "image",
        ["FileType"] = "file",
    };

    private static readonly Dictionary<AttributeRequiredLevel, string?> RequiredLevels = new()
    {
        [AttributeRequiredLevel.None] = null,
        [AttributeRequiredLevel.Recommended] = "recommended",
        [AttributeRequiredLevel.ApplicationRequired] = "applicationRequired",
        [AttributeRequiredLevel.SystemRequired] = "systemRequired",
    };

    /// <summary>Maps a table; relationships and keys only when the metadata carries them.</summary>
    /// <param name="entity">The SDK metadata.</param>
    /// <returns>The table.</returns>
    public static TableInfo Table(EntityMetadata entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return new TableInfo
        {
            Name = entity.LogicalName,
            DisplayName = Text(entity.DisplayName),
            EntitySet = entity.EntitySetName,
            PrimaryId = entity.PrimaryIdAttribute,
            PrimaryName = entity.PrimaryNameAttribute,
            Columns = [.. (entity.Attributes ?? []).Where(column => column.AttributeOf is null).Select(Column).OrderBy(column => column.Name, StringComparer.Ordinal)],
            Keys = [.. (entity.Keys ?? []).Select(key => new KeyInfo(key.LogicalName, key.KeyAttributes ?? []))],
            Relationships = Relationships(entity),
            Id = entity.MetadataId,
        };
    }

    /// <summary>Maps a column.</summary>
    /// <param name="column">The SDK metadata.</param>
    /// <returns>The column.</returns>
    public static ColumnInfo Column(AttributeMetadata column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var optionSet = (column as EnumAttributeMetadata)?.OptionSet;
        return new ColumnInfo
        {
            Name = column.LogicalName,
            Type = TypeName(column),
            DisplayName = Text(column.DisplayName),
            Required = column.RequiredLevel is { } level ? RequiredLevels.GetValueOrDefault(level.Value) : null,
            ReadOnly = column.IsValidForCreate == false && column.IsValidForUpdate == false,
            NoCreate = column.IsValidForCreate == false,
            NoUpdate = column.IsValidForUpdate == false,
            Targets = (column as LookupAttributeMetadata)?.Targets,
            OptionSet = optionSet?.IsGlobal == true ? optionSet.Name : null,
            Options = optionSet is null ? null : Options(optionSet),
            Id = column.MetadataId,
        };
    }

    /// <summary>Maps a global choice.</summary>
    /// <param name="optionSet">The SDK metadata.</param>
    /// <returns>The choice.</returns>
    public static ChoiceSetInfo ChoiceSet(OptionSetMetadata optionSet)
    {
        ArgumentNullException.ThrowIfNull(optionSet);
        return new ChoiceSetInfo(optionSet.Name, Text(optionSet.DisplayName), Options(optionSet));
    }

    /// <summary>Returns the type name of a column.</summary>
    /// <param name="column">The SDK metadata.</param>
    /// <returns>The type name.</returns>
    public static string TypeName(AttributeMetadata column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.AttributeTypeName?.Value is { } typeName && VirtualTypeNames.TryGetValue(typeName, out var virtualName))
        {
            return virtualName;
        }

        var code = column.AttributeType ?? AttributeTypeCode.Virtual;
        return TypeNames.TryGetValue(code, out var name) ? name : CamelCase(code.ToString());
    }

    /// <summary>The user's label, else the English one, else the first one.</summary>
    /// <param name="label">The label.</param>
    /// <returns>The text, or null.</returns>
    public static string? Text(Label? label)
    {
        if (label is null)
        {
            return null;
        }

        var localized = label.UserLocalizedLabel
            ?? label.LocalizedLabels.FirstOrDefault(candidate => candidate.LanguageCode == SnapshotMetadataSource.Language)
            ?? label.LocalizedLabels.FirstOrDefault();
        return localized?.Label;
    }

    private static ChoiceOption[] Options(OptionSetMetadata optionSet) =>
        [.. optionSet.Options.Where(option => option.Value.HasValue).Select(option => new ChoiceOption(option.Value!.Value, Text(option.Label)))];

    private static RelationshipInfo[] Relationships(EntityMetadata entity) =>
    [
        .. (entity.OneToManyRelationships ?? []).Select(one =>
            new RelationshipInfo(one.SchemaName, RelationshipKinds.OneToMany, one.ReferencingEntity, one.ReferencingAttribute)),
        .. (entity.ManyToOneRelationships ?? []).Select(many =>
            new RelationshipInfo(many.SchemaName, RelationshipKinds.ManyToOne, many.ReferencedEntity, many.ReferencingAttribute)),
        .. (entity.ManyToManyRelationships ?? []).Select(many =>
            new RelationshipInfo(many.SchemaName, RelationshipKinds.ManyToMany, OtherSide(entity.LogicalName, many), null)),
    ];

    private static string OtherSide(string table, ManyToManyRelationshipMetadata relationship) =>
        string.Equals(relationship.Entity1LogicalName, table, StringComparison.OrdinalIgnoreCase)
            ? relationship.Entity2LogicalName
            : relationship.Entity1LogicalName;

    private static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
