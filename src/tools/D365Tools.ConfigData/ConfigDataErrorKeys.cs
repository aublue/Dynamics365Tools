// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData;

/// <summary>
/// Error keys of the configuration data commands. The English texts live in <c>i18n/en.json</c>; a test keeps both in
/// sync.
/// </summary>
public static class ConfigDataErrorKeys
{
    /// <summary>The operation is not allowed for the environment type. Placeholders: <c>{name}</c>, <c>{type}</c>, <c>{operation}</c>.</summary>
    public static readonly TranslationKey EnvironmentNotAllowed = new("configdata.guard.environmentNotAllowed");

    /// <summary>The schema file does not exist. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey SchemaFileMissing = new("configdata.schema.fileMissing");

    /// <summary>The schema file is not well-formed XML of the expected shape. Placeholders: <c>{path}</c>, <c>{detail}</c>.</summary>
    public static readonly TranslationKey SchemaInvalid = new("configdata.schema.invalid");

    /// <summary>An element of the schema lacks a required attribute. Placeholders: <c>{table}</c>, <c>{element}</c>, <c>{attribute}</c>.</summary>
    public static readonly TranslationKey SchemaAttributeMissing = new("configdata.schema.attributeMissing");

    /// <summary>A table appears twice in the schema. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey TableDuplicate = new("configdata.schema.tableDuplicate");

    /// <summary>A field appears twice in a table of the schema. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey FieldDuplicate = new("configdata.schema.fieldDuplicate");

    /// <summary>A field type is not supported. Placeholders: <c>{table}</c>, <c>{column}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey FieldUnsupported = new("configdata.schema.fieldUnsupported");

    /// <summary>The primary id field of a table is not a guid field of the schema. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey PrimaryKeyMissing = new("configdata.schema.primaryKeyMissing");

    /// <summary>A lookup field has no target table. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey LookupTargetMissing = new("configdata.schema.lookupTargetMissing");

    /// <summary>A many-to-many relationship is incomplete or reflexive. Placeholders: <c>{table}</c>, <c>{relationship}</c>.</summary>
    public static readonly TranslationKey RelationshipInvalid = new("configdata.schema.relationshipInvalid");

    /// <summary>A filter of the schema cannot be used. Placeholders: <c>{table}</c>, <c>{detail}</c>.</summary>
    public static readonly TranslationKey FilterInvalid = new("configdata.schema.filterInvalid");

    /// <summary>Key lookups form a cycle. Placeholder: <c>{tables}</c>.</summary>
    public static readonly TranslationKey DependencyCycle = new("configdata.schema.dependencyCycle");

    /// <summary>The data file does not exist. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey DataFileMissing = new("configdata.data.fileMissing");

    /// <summary>The data file is not well-formed XML of the expected shape. Placeholders: <c>{path}</c>, <c>{detail}</c>.</summary>
    public static readonly TranslationKey DataInvalid = new("configdata.data.invalid");

    /// <summary>The data file contains a table that the schema does not list. Placeholders: <c>{path}</c>, <c>{table}</c>.</summary>
    public static readonly TranslationKey TableUnknown = new("configdata.data.tableUnknown");

    /// <summary>The data file contains a field or relationship that the schema does not list for its table. Placeholders: <c>{path}</c>, <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ColumnUnknown = new("configdata.data.columnUnknown");

    /// <summary>A value does not fit its field. Placeholders: <c>{table}</c>, <c>{column}</c>, <c>{row}</c>.</summary>
    public static readonly TranslationKey InvalidValue = new("configdata.data.invalidValue");

    /// <summary>Two records of a table have the same id. Placeholders: <c>{table}</c>, <c>{row}</c>.</summary>
    public static readonly TranslationKey DuplicateRecord = new("configdata.data.duplicateRecord");

    /// <summary>Two records have the same updateCompare values. Placeholders: <c>{table}</c>, <c>{key}</c>.</summary>
    public static readonly TranslationKey DuplicateKey = new("configdata.data.duplicateKey");

    /// <summary>A lookup references a record that neither the data nor the environment has. Placeholders: <c>{table}</c>, <c>{column}</c>, <c>{row}</c>.</summary>
    public static readonly TranslationKey UnresolvedLookup = new("configdata.data.unresolvedLookup");

    /// <summary>The data package lacks a file. Placeholders: <c>{path}</c>, <c>{entry}</c>.</summary>
    public static readonly TranslationKey PackageEntryMissing = new("configdata.data.entryMissing");

    /// <summary>The deletion list is not valid JSON of the expected shape. Placeholders: <c>{path}</c>, <c>{detail}</c>.</summary>
    public static readonly TranslationKey DeletionsInvalid = new("configdata.deletions.invalid");

    /// <summary>The deletion list names a table that the schema does not list. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey DeletionTableUnknown = new("configdata.deletions.tableUnknown");

    /// <summary>A deactivation names a table without a state field in the schema. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey DeletionNotDeactivatable = new("configdata.deletions.notDeactivatable");

    /// <summary>A record is both in the data and in the deletion list. Placeholders: <c>{table}</c>, <c>{row}</c>.</summary>
    public static readonly TranslationKey DeletionConflict = new("configdata.deletions.conflict");

    /// <summary>The batch size is out of range. Placeholder: <c>{size}</c>.</summary>
    public static readonly TranslationKey BatchSizeInvalid = new("configdata.import.batchSizeInvalid");

    /// <summary>A request of the import failed. Placeholders: <c>{index}</c>, <c>{message}</c>.</summary>
    public static readonly TranslationKey RequestFailed = new("configdata.import.requestFailed");
}
