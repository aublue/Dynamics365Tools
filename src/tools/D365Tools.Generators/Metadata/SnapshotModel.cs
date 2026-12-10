// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace D365Tools.Generators.Metadata;

/// <summary>
/// The column types a snapshot can describe. JSON uses the camel-case name unless a member states another one.
/// </summary>
public enum AttributeType
{
    /// <summary>Single line of text.</summary>
    [JsonStringEnumMemberName("string")]
    Text,

    /// <summary>Multiple lines of text.</summary>
    Memo,

    /// <summary>Whole number (32 bit).</summary>
    [JsonStringEnumMemberName("integer")]
    WholeNumber,

    /// <summary>Big integer (64 bit).</summary>
    BigInt,

    /// <summary>Decimal number.</summary>
    [JsonStringEnumMemberName("decimal")]
    DecimalNumber,

    /// <summary>Floating point number.</summary>
    [JsonStringEnumMemberName("double")]
    FloatingPoint,

    /// <summary>Currency.</summary>
    Money,

    /// <summary>Yes/no.</summary>
    Boolean,

    /// <summary>Date and time.</summary>
    DateTime,

    /// <summary>Lookup to one or more tables.</summary>
    Lookup,

    /// <summary>Customer lookup.</summary>
    Customer,

    /// <summary>Owner lookup.</summary>
    Owner,

    /// <summary>Choice.</summary>
    Picklist,

    /// <summary>Status (state code).</summary>
    State,

    /// <summary>Status reason (status code).</summary>
    Status,

    /// <summary>Choices (multi-select).</summary>
    MultiSelect,

    /// <summary>Unique identifier.</summary>
    UniqueIdentifier,

    /// <summary>Image.</summary>
    Image,

    /// <summary>File.</summary>
    File,
}

/// <summary>How strongly a column value is required.</summary>
public enum RequiredLevel
{
    /// <summary>Optional.</summary>
    None,

    /// <summary>Business recommended.</summary>
    Recommended,

    /// <summary>Business required.</summary>
    ApplicationRequired,

    /// <summary>Required by the system.</summary>
    SystemRequired,
}

/// <summary>How a date and time column treats time zones.</summary>
public enum DateTimeBehavior
{
    /// <summary>Stored as UTC, shown in the user's time zone.</summary>
    UserLocal,

    /// <summary>A date without time and time zone.</summary>
    DateOnly,

    /// <summary>Date and time without time zone conversion.</summary>
    TimeZoneIndependent,
}

/// <summary>Who owns the rows of a table.</summary>
public enum OwnershipType
{
    /// <summary>No owner.</summary>
    None,

    /// <summary>Owned by a user or team.</summary>
    UserOwned,

    /// <summary>Owned by the organization.</summary>
    OrganizationOwned,

    /// <summary>Owned by a business unit.</summary>
    BusinessOwned,
}

/// <summary>What a custom API is bound to.</summary>
public enum CustomApiBinding
{
    /// <summary>Unbound.</summary>
    Global,

    /// <summary>Bound to one row of a table.</summary>
    Entity,

    /// <summary>Bound to a collection of rows of a table.</summary>
    EntityCollection,
}

/// <summary>The types of custom API request parameters and response properties.</summary>
public enum CustomApiFieldType
{
    /// <summary>Boolean.</summary>
    Boolean,

    /// <summary>Date and time.</summary>
    DateTime,

    /// <summary>Decimal number.</summary>
    [JsonStringEnumMemberName("decimal")]
    DecimalNumber,

    /// <summary>A row.</summary>
    Entity,

    /// <summary>A collection of rows.</summary>
    EntityCollection,

    /// <summary>A reference to a row.</summary>
    EntityReference,

    /// <summary>Floating point number.</summary>
    [JsonStringEnumMemberName("float")]
    FloatingPoint,

    /// <summary>Whole number.</summary>
    [JsonStringEnumMemberName("integer")]
    WholeNumber,

    /// <summary>Currency.</summary>
    Money,

    /// <summary>Choice value.</summary>
    Picklist,

    /// <summary>Text.</summary>
    [JsonStringEnumMemberName("string")]
    Text,

    /// <summary>Array of texts.</summary>
    StringArray,

    /// <summary>Unique identifier.</summary>
    [JsonStringEnumMemberName("guid")]
    UniqueIdentifier,
}

/// <summary>The kinds of forms a snapshot describes.</summary>
public enum FormType
{
    /// <summary>Main form.</summary>
    Main,

    /// <summary>Quick create form.</summary>
    QuickCreate,
}

/// <summary>Controls that are not bound to a column.</summary>
public enum FormControlKind
{
    /// <summary>Subgrid.</summary>
    Subgrid,

    /// <summary>Web resource.</summary>
    WebResource,

    /// <summary>IFRAME.</summary>
    Iframe,

    /// <summary>Quick view form.</summary>
    QuickView,

    /// <summary>Any other unbound control, for example the timeline.</summary>
    Other,
}

/// <summary>A control of a form: bound to a column, or an unbound control of a given kind.</summary>
public sealed record FormControlMetadata
{
    /// <summary>Gets the control name that <c>getControl</c> takes.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the logical name of the column the control is bound to.</summary>
    public string? Column { get; init; }

    /// <summary>Gets the kind of an unbound control.</summary>
    public FormControlKind? Kind { get; init; }
}

/// <summary>A section of a form tab.</summary>
public sealed record FormSectionMetadata
{
    /// <summary>Gets the section name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the controls, in form order.</summary>
    public required IReadOnlyList<FormControlMetadata> Controls { get; init; }
}

/// <summary>A tab of a form.</summary>
public sealed record FormTabMetadata
{
    /// <summary>Gets the tab name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the sections, in form order.</summary>
    public required IReadOnlyList<FormSectionMetadata> Sections { get; init; }
}

/// <summary>A form of a table.</summary>
public sealed record FormMetadata
{
    /// <summary>Gets the form id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the form name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the form type.</summary>
    public required FormType Type { get; init; }

    /// <summary>Gets the controls in the form header.</summary>
    public IReadOnlyList<FormControlMetadata> Header { get; init; } = [];

    /// <summary>Gets the tabs, in form order.</summary>
    public required IReadOnlyList<FormTabMetadata> Tabs { get; init; }

    /// <summary>Gets every control of the form: header first, then tabs and sections in form order.</summary>
    [JsonIgnore]
    public IEnumerable<FormControlMetadata> Controls =>
        Header.Concat(Tabs.SelectMany(tab => tab.Sections).SelectMany(section => section.Controls));
}

/// <summary>The envelope every snapshot file starts with.</summary>
public abstract record SnapshotFile
{
    /// <summary>Gets the JSON schema reference; ignored by the reader.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>Gets the version of the snapshot format.</summary>
    public required int FormatVersion { get; init; }

    /// <summary>Gets the kind of file: <c>table</c>, <c>optionSets</c> or <c>customApis</c>.</summary>
    public required string Kind { get; init; }
}

/// <summary>One option of a choice.</summary>
public sealed record OptionMetadata
{
    /// <summary>Gets the stored value.</summary>
    public required int Value { get; init; }

    /// <summary>Gets the labels by LCID.</summary>
    public required IReadOnlyDictionary<int, string> Labels { get; init; }
}

/// <summary>A global choice.</summary>
public sealed record OptionSetMetadata
{
    /// <summary>Gets the name of the choice.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the display names by LCID.</summary>
    public required IReadOnlyDictionary<int, string> DisplayName { get; init; }

    /// <summary>Gets the options.</summary>
    public required IReadOnlyList<OptionMetadata> Options { get; init; }
}

/// <summary>A column.</summary>
public sealed record AttributeMetadata
{
    /// <summary>Gets the logical name.</summary>
    public required string LogicalName { get; init; }

    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the type.</summary>
    public required AttributeType Type { get; init; }

    /// <summary>Gets the required level.</summary>
    public required RequiredLevel RequiredLevel { get; init; }

    /// <summary>Gets the display names by LCID.</summary>
    public required IReadOnlyDictionary<int, string> DisplayName { get; init; }

    /// <summary>Gets a value indicating whether the column can be set when a row is created.</summary>
    public required bool IsValidForCreate { get; init; }

    /// <summary>Gets a value indicating whether the column can be set when a row is updated.</summary>
    public required bool IsValidForUpdate { get; init; }

    /// <summary>Gets a value indicating whether the column can be read.</summary>
    public required bool IsValidForRead { get; init; }

    /// <summary>Gets a value indicating whether the column is a customization.</summary>
    public required bool IsCustom { get; init; }

    /// <summary>Gets the maximum length of text columns.</summary>
    public int? MaxLength { get; init; }

    /// <summary>Gets the number of decimal places of numeric columns.</summary>
    public int? Precision { get; init; }

    /// <summary>Gets the behavior of date and time columns.</summary>
    public DateTimeBehavior? DateTimeBehavior { get; init; }

    /// <summary>Gets the logical names of the tables a lookup can reference.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the name of the global choice a choice column uses.</summary>
    public string? OptionSet { get; init; }

    /// <summary>Gets the options of a choice column with a local choice.</summary>
    public IReadOnlyList<OptionMetadata>? Options { get; init; }
}

/// <summary>An alternate key.</summary>
public sealed record KeyMetadata
{
    /// <summary>Gets the logical name.</summary>
    public required string LogicalName { get; init; }

    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the logical names of the key columns, in key order.</summary>
    public required IReadOnlyList<string> Attributes { get; init; }
}

/// <summary>A relationship in which the table is referenced by rows of another table.</summary>
public sealed record OneToManyMetadata
{
    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the logical name of the table that holds the lookup.</summary>
    public required string ReferencingTable { get; init; }

    /// <summary>Gets the logical name of the lookup column on the referencing table.</summary>
    public required string ReferencingAttribute { get; init; }

    /// <summary>
    /// Gets the name of the Web API navigation property of this table for the relationship (format version 2).
    /// When it is missing, the generator uses the lookup column for many-to-one relationships and the schema name
    /// otherwise.
    /// </summary>
    public string? NavigationProperty { get; init; }
}

/// <summary>A relationship in which the table references a row of another table.</summary>
public sealed record ManyToOneMetadata
{
    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the logical name of the referenced table.</summary>
    public required string ReferencedTable { get; init; }

    /// <summary>Gets the logical name of the lookup column on this table.</summary>
    public required string ReferencingAttribute { get; init; }

    /// <summary>
    /// Gets the name of the Web API navigation property of this table for the relationship (format version 2).
    /// When it is missing, the generator uses the lookup column for many-to-one relationships and the schema name
    /// otherwise.
    /// </summary>
    public string? NavigationProperty { get; init; }
}

/// <summary>A many-to-many relationship.</summary>
public sealed record ManyToManyMetadata
{
    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the logical name of the intersect table.</summary>
    public required string IntersectTable { get; init; }

    /// <summary>Gets the logical name of the table on the other side.</summary>
    public required string OtherTable { get; init; }

    /// <summary>
    /// Gets the name of the Web API navigation property of this table for the relationship (format version 2).
    /// When it is missing, the generator uses the lookup column for many-to-one relationships and the schema name
    /// otherwise.
    /// </summary>
    public string? NavigationProperty { get; init; }
}

/// <summary>A table; the content of <c>tables/&lt;logical name&gt;.json</c>.</summary>
public sealed record TableMetadata : SnapshotFile
{
    /// <summary>Gets the logical name.</summary>
    public required string LogicalName { get; init; }

    /// <summary>Gets the schema name.</summary>
    public required string SchemaName { get; init; }

    /// <summary>Gets the entity set name of the Web API.</summary>
    public required string EntitySetName { get; init; }

    /// <summary>Gets the logical name of the primary key column.</summary>
    public required string PrimaryIdAttribute { get; init; }

    /// <summary>Gets the logical name of the primary name column, if the table has one.</summary>
    public string? PrimaryNameAttribute { get; init; }

    /// <summary>Gets the ownership type.</summary>
    public required OwnershipType OwnershipType { get; init; }

    /// <summary>Gets the object type code; it differs between environments for custom tables.</summary>
    public int? ObjectTypeCode { get; init; }

    /// <summary>Gets the display names by LCID.</summary>
    public required IReadOnlyDictionary<int, string> DisplayName { get; init; }

    /// <summary>Gets the plural display names by LCID.</summary>
    public required IReadOnlyDictionary<int, string> DisplayCollectionName { get; init; }

    /// <summary>Gets the columns.</summary>
    public required IReadOnlyList<AttributeMetadata> Attributes { get; init; }

    /// <summary>Gets the alternate keys.</summary>
    public required IReadOnlyList<KeyMetadata> Keys { get; init; }

    /// <summary>Gets the relationships in which this table is referenced.</summary>
    public required IReadOnlyList<OneToManyMetadata> OneToMany { get; init; }

    /// <summary>Gets the relationships in which this table references another one.</summary>
    public required IReadOnlyList<ManyToOneMetadata> ManyToOne { get; init; }

    /// <summary>Gets the many-to-many relationships.</summary>
    public required IReadOnlyList<ManyToManyMetadata> ManyToMany { get; init; }

    /// <summary>Gets the forms of the table (format version 2).</summary>
    public IReadOnlyList<FormMetadata> Forms { get; init; } = [];
}

/// <summary>The content of <c>optionsets.json</c>.</summary>
public sealed record OptionSetFile : SnapshotFile
{
    /// <summary>Gets the global choices.</summary>
    public required IReadOnlyList<OptionSetMetadata> OptionSets { get; init; }
}

/// <summary>A request parameter or response property of a custom API.</summary>
public sealed record CustomApiField
{
    /// <summary>Gets the unique name.</summary>
    public required string UniqueName { get; init; }

    /// <summary>Gets the type.</summary>
    public required CustomApiFieldType Type { get; init; }

    /// <summary>Gets a value indicating whether a request parameter may be left out.</summary>
    public bool IsOptional { get; init; }

    /// <summary>Gets the logical name of the table of entity-typed values, if it is fixed.</summary>
    public string? Table { get; init; }
}

/// <summary>A custom API.</summary>
public sealed record CustomApiMetadata
{
    /// <summary>Gets the unique name, which is the message name.</summary>
    public required string UniqueName { get; init; }

    /// <summary>Gets the binding.</summary>
    public required CustomApiBinding BindingType { get; init; }

    /// <summary>Gets the logical name of the bound table; required unless the API is unbound.</summary>
    public string? BoundTable { get; init; }

    /// <summary>Gets a value indicating whether the API is a function instead of an action.</summary>
    public required bool IsFunction { get; init; }

    /// <summary>Gets the request parameters.</summary>
    public required IReadOnlyList<CustomApiField> RequestParameters { get; init; }

    /// <summary>Gets the response properties.</summary>
    public required IReadOnlyList<CustomApiField> ResponseProperties { get; init; }
}

/// <summary>The content of <c>customapis.json</c>.</summary>
public sealed record CustomApiFile : SnapshotFile
{
    /// <summary>Gets the custom APIs.</summary>
    public required IReadOnlyList<CustomApiMetadata> CustomApis { get; init; }
}

/// <summary>
/// The validated metadata of one configuration: the configured tables and custom APIs and every global choice
/// of the snapshot. All lists are sorted ordinally by name, so output does not depend on file order.
/// </summary>
/// <param name="Folder">The snapshot folder, relative to the configuration directory.</param>
/// <param name="Tables">The tables, by logical name.</param>
/// <param name="OptionSets">The global choices, by name.</param>
/// <param name="CustomApis">The custom APIs, by unique name.</param>
public sealed record MetadataSnapshot(
    string Folder,
    IReadOnlyList<TableMetadata> Tables,
    IReadOnlyList<OptionSetMetadata> OptionSets,
    IReadOnlyList<CustomApiMetadata> CustomApis)
{
    /// <summary>The oldest snapshot format version this generator reads.</summary>
    public const int MinimumFormatVersion = 1;

    /// <summary>The newest snapshot format version this generator reads; it adds forms and navigation properties.</summary>
    public const int CurrentFormatVersion = 2;

    /// <summary>The name of the file with the global choices.</summary>
    public const string OptionSetsFileName = "optionsets.json";

    /// <summary>The name of the file with the custom APIs.</summary>
    public const string CustomApisFileName = "customapis.json";

    /// <summary>Returns the path of a table file relative to the snapshot folder.</summary>
    /// <param name="logicalName">The logical name of the table.</param>
    /// <returns>The path with <c>/</c> separators.</returns>
    public static string TableFileName(string logicalName) => "tables/" + logicalName + ".json";
}
