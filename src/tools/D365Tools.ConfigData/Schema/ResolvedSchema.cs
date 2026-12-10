// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.ConfigData.Schema;

/// <summary>The field types of the Configuration Migration schema that the tool transports.</summary>
internal enum CmtType
{
    /// <summary>Text (<c>string</c>).</summary>
    String,

    /// <summary>A unique identifier (<c>guid</c>).</summary>
    Guid,

    /// <summary>A whole number (<c>number</c>).</summary>
    Number,

    /// <summary>A big integer (<c>bigint</c>).</summary>
    BigInt,

    /// <summary>A decimal number (<c>decimal</c>).</summary>
    Decimal,

    /// <summary>A floating point number (<c>float</c>).</summary>
    Float,

    /// <summary>A currency amount (<c>money</c>).</summary>
    Money,

    /// <summary>Yes/no (<c>bool</c>).</summary>
    Bool,

    /// <summary>A date and time (<c>datetime</c>).</summary>
    DateTime,

    /// <summary>A choice (<c>optionsetvalue</c>).</summary>
    OptionSetValue,

    /// <summary>A multi-select choice (<c>optionsetvaluecollection</c>).</summary>
    OptionSetValueCollection,

    /// <summary>The status (<c>state</c>).</summary>
    State,

    /// <summary>The status reason (<c>status</c>).</summary>
    Status,

    /// <summary>A lookup (<c>entityreference</c>).</summary>
    EntityReference,
}

/// <summary>A transported field.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="Type">The type.</param>
/// <param name="Targets">The target tables of a lookup.</param>
internal sealed record SchemaColumn(string Name, CmtType Type, IReadOnlyList<string> Targets)
{
    /// <summary>Gets a value indicating whether the field is a lookup.</summary>
    public bool IsLookup => Type == CmtType.EntityReference;

    /// <summary>Gets a value indicating whether the field is the status or status reason.</summary>
    public bool IsState => Type is CmtType.State or CmtType.Status;
}

/// <summary>One condition of a table filter.</summary>
/// <param name="Column">The field.</param>
/// <param name="Operator">The operator.</param>
/// <param name="Values">The SDK values.</param>
internal sealed record SchemaCondition(string Column, ConditionOperator Operator, IReadOnlyList<object> Values)
{
    /// <summary>Creates the query condition.</summary>
    /// <returns>The condition.</returns>
    public ConditionExpression ToExpression() => new(Column, Operator, Values.ToArray());
}

/// <summary>A many-to-many relationship whose associations are transported with the table.</summary>
/// <param name="Name">The relationship name.</param>
/// <param name="IntersectTable">The intersect table (<c>relatedEntityName</c>).</param>
/// <param name="TableColumn">The id column of this table in the intersect table.</param>
/// <param name="OtherTable">The other table (<c>m2mTargetEntity</c>).</param>
/// <param name="OtherColumn">The id column of the other table (<c>m2mTargetEntityPrimaryKey</c>).</param>
internal sealed record SchemaRelationship(string Name, string IntersectTable, string TableColumn, string OtherTable, string OtherColumn);

/// <summary>A table of the schema, resolved for export and import.</summary>
internal sealed record SchemaTable
{
    /// <summary>Gets the logical name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the display name.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Gets the primary id field.</summary>
    public required string PrimaryId { get; init; }

    /// <summary>Gets the fields besides the primary id, ordered by name.</summary>
    public required IReadOnlyList<SchemaColumn> Columns { get; init; }

    /// <summary>Gets the <c>updateCompare</c> fields besides the primary id; empty when records match by id only.</summary>
    public required IReadOnlyList<SchemaColumn> Key { get; init; }

    /// <summary>Gets the conditions that select the records of export, diff and extras.</summary>
    public required IReadOnlyList<SchemaCondition> Filter { get; init; }

    /// <summary>Gets the many-to-many relationships.</summary>
    public required IReadOnlyList<SchemaRelationship> ManyToMany { get; init; }

    /// <summary>Gets the lookup fields written in the second pass (self references and references to later tables).</summary>
    public IReadOnlySet<string> Deferred { get; init; } = new HashSet<string>();

    /// <summary>Gets the tables that must be imported first: targets of key lookups.</summary>
    public IReadOnlyList<string> HardDependencies { get; init; } = [];

    /// <summary>Gets the tables that should be imported first: targets of the other lookups.</summary>
    public IReadOnlyList<string> SoftDependencies { get; init; } = [];

    /// <summary>Gets the status field, if the schema lists one.</summary>
    public SchemaColumn? State => Columns.FirstOrDefault(column => column.Type == CmtType.State);

    /// <summary>Finds a field.</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The field, or <see langword="null"/>.</returns>
    public SchemaColumn? Column(string name) => Columns.FirstOrDefault(column => column.Name == name);
}

/// <summary>The resolved schema.</summary>
/// <param name="Tables">The tables in import order.</param>
/// <param name="FileOrder">The table names in the order of the schema file, used for the data file.</param>
internal sealed record ResolvedSchema(IReadOnlyList<SchemaTable> Tables, IReadOnlyList<string> FileOrder)
{
    /// <summary>Finds a table.</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The table, or <see langword="null"/>.</returns>
    public SchemaTable? Table(string name) => Tables.FirstOrDefault(table => table.Name == name);
}
