// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Metadata.Rules;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>Names of SDK types and attributes used by the generated C#.</summary>
internal static class Sdk
{
    public const string Namespace = "global::Microsoft.Xrm.Sdk.";
    public const string Guid = "global::System.Guid";
    public const string GeneratedCode = "[global::System.CodeDom.Compiler.GeneratedCode(\"D365Tools.Generators\", \"1.0.0\")]";
    public const string DataContract = "global::System.Runtime.Serialization.DataContract";
}

/// <summary>Writes the class of one table.</summary>
internal sealed class TableWriter
{
    private static readonly Dictionary<AttributeType, string> ClrTypes = new()
    {
        [AttributeType.Text] = "string",
        [AttributeType.Memo] = "string",
        [AttributeType.WholeNumber] = "int?",
        [AttributeType.BigInt] = "long?",
        [AttributeType.DecimalNumber] = "decimal?",
        [AttributeType.FloatingPoint] = "double?",
        [AttributeType.Money] = Sdk.Namespace + "Money",
        [AttributeType.Boolean] = "bool?",
        [AttributeType.DateTime] = "global::System.DateTime?",
        [AttributeType.Lookup] = Sdk.Namespace + "EntityReference",
        [AttributeType.Customer] = Sdk.Namespace + "EntityReference",
        [AttributeType.Owner] = Sdk.Namespace + "EntityReference",
        [AttributeType.Picklist] = Sdk.Namespace + "OptionSetValue",
        [AttributeType.State] = Sdk.Namespace + "OptionSetValue",
        [AttributeType.Status] = Sdk.Namespace + "OptionSetValue",
        [AttributeType.MultiSelect] = Sdk.Namespace + "OptionSetValueCollection",
        [AttributeType.UniqueIdentifier] = Sdk.Guid + "?",
        [AttributeType.Image] = "byte[]",
        [AttributeType.File] = Sdk.Guid + "?",
    };

    private readonly TablePlan _plan;
    private readonly TableMetadata _table;
    private readonly int _language;
    private readonly CodeWriter _writer = new(4);

    private TableWriter(TablePlan plan, int language)
    {
        _plan = plan;
        _table = plan.Table;
        _language = language;
    }

    /// <summary>Returns the content of the file for a table.</summary>
    /// <param name="plan">The table with its C# names.</param>
    /// <param name="namespaceName">The namespace of the generated types.</param>
    /// <param name="language">The LCID of the labels to use.</param>
    public static string Write(TablePlan plan, string namespaceName, int language) => new TableWriter(plan, language).Write(namespaceName);

    private string Write(string namespaceName)
    {
        var label = MetadataNames.Label(_table.DisplayName, _language) ?? _table.SchemaName;
        _writer.Open("namespace " + namespaceName)
            .Line($"/// <summary>{CSharpNames.Xml(label)} (table <c>{_table.LogicalName}</c>, {MetadataNames.Json(_table.OwnershipType)}).</summary>")
            .Line(Sdk.GeneratedCode)
            .Line($"[{Sdk.DataContract}]")
            .Line($"[{Sdk.Namespace}Client.EntityLogicalName(EntityLogicalName)]")
            .Open($"public partial class {_plan.ClassName} : {Sdk.Namespace}Entity");
        WriteConstants();
        WriteIdentity();
        WriteFields();
        WriteLookupTargets();
        WriteRelationships();
        WriteKeys();
        foreach (var property in _plan.Properties)
        {
            _writer.Line();
            WriteProperty(property);
        }

        return _writer.Close().Close().ToString();
    }

    private void Constant(string summary, string name, string value) =>
        _writer.Line($"/// <summary>{summary}</summary>").Line($"public const string {name} = {StringLiteral.Quote(value)};");

    private void WriteConstants()
    {
        Constant("The logical name of the table.", "EntityLogicalName", _table.LogicalName);
        _writer.Line();
        Constant("The schema name of the table.", "EntitySchemaName", _table.SchemaName);
        _writer.Line();
        Constant("The entity set name of the table in the Web API.", "EntitySetName", _table.EntitySetName);
        _writer.Line();
        Constant("The logical name of the primary key column.", "PrimaryIdAttribute", _table.PrimaryIdAttribute);
        if (_table.PrimaryNameAttribute is { } primaryName)
        {
            _writer.Line();
            Constant("The logical name of the primary name column.", "PrimaryNameAttribute", primaryName);
        }

        if (_table.ObjectTypeCode is { } code)
        {
            _writer.Line()
                .Line("/// <summary>The object type code in the environment the snapshot was taken from.</summary>")
                .Line($"public const int EntityTypeCode = {code.ToString(CultureInfo.InvariantCulture)};");
        }
    }

    private void WriteIdentity()
    {
        _writer.Line()
            .Line("/// <summary>Creates a row without values.</summary>")
            .Line($"public {_plan.ClassName}()")
            .Indent()
            .Line(": base(EntityLogicalName)")
            .Outdent()
            .Line("{")
            .Line("}")
            .Line()
            .Line("/// <summary>Gets or sets the row id; setting it also sets or removes the primary key column.</summary>")
            .Open($"public override {Sdk.Guid} Id")
            .Line("get { return base.Id; }")
            .Open("set")
            .Line("base.Id = value;")
            .Open($"if (value == {Sdk.Guid}.Empty)")
            .Line("Attributes.Remove(PrimaryIdAttribute);")
            .Close()
            .Open("else")
            .Line("SetAttributeValue(PrimaryIdAttribute, value);")
            .Close()
            .Close()
            .Close();
    }

    private void OpenNested(string summary, string name) =>
        _writer.Line().Line($"/// <summary>{summary}</summary>").Open("public static class " + name);

    private void WriteFields()
    {
        OpenNested("Logical names of the columns.", "Fields");
        foreach (var property in _plan.Properties)
        {
            _writer.Line($"public const string {property.Name} = {StringLiteral.Quote(property.Attribute.LogicalName)};");
        }

        _writer.Close();
    }

    private void WriteLookupTargets()
    {
        var lookups = _plan.Properties.Where(property => AttributeKinds.IsLookup(property.Attribute.Type)).ToArray();
        if (lookups.Length == 0)
        {
            return;
        }

        OpenNested("Logical names of the tables that the lookup columns can reference.", "LookupTargets");
        foreach (var lookup in lookups)
        {
            var names = new NameScope(lookup.Name);
            _writer.Line($"/// <summary>Targets of <c>{lookup.Attribute.LogicalName}</c>.</summary>")
                .Open("public static class " + lookup.Name);
            foreach (var target in lookup.Attribute.Targets!.Order(StringComparer.Ordinal))
            {
                _writer.Line($"public const string {names.Claim(CSharpNames.Pascal(target))} = {StringLiteral.Quote(target)};");
            }

            _writer.Close();
        }

        _writer.Close();
    }

    private void WriteRelationships()
    {
        var relationships = _table.OneToMany.Select(relationship => (relationship.SchemaName, Summary: $"One-to-many: rows of <c>{relationship.ReferencingTable}</c> reference this table through <c>{relationship.ReferencingAttribute}</c>."))
            .Concat(_table.ManyToOne.Select(relationship => (relationship.SchemaName, Summary: $"Many-to-one: <c>{relationship.ReferencingAttribute}</c> references <c>{relationship.ReferencedTable}</c>.")))
            .Concat(_table.ManyToMany.Select(relationship => (relationship.SchemaName, Summary: $"Many-to-many with <c>{relationship.OtherTable}</c> through <c>{relationship.IntersectTable}</c>.")))
            .GroupBy(relationship => relationship.SchemaName, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToArray();
        if (relationships.Length == 0)
        {
            return;
        }

        var names = new NameScope("Relationships");
        OpenNested("Schema names of the relationships of the table.", "Relationships");
        foreach (var relationship in relationships)
        {
            _writer.Line($"/// <summary>{string.Join(" ", relationship.Select(entry => entry.Summary))}</summary>")
                .Line($"public const string {names.Claim(CSharpNames.Pascal(relationship.Key))} = {StringLiteral.Quote(relationship.Key)};");
        }

        _writer.Close();
    }

    private void WriteKeys()
    {
        var keys = _table.Keys.OrderBy(key => key.LogicalName, StringComparer.Ordinal).ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        var names = new NameScope("Keys");
        var named = keys.Select(key => (Key: key, Name: names.Claim(CSharpNames.Pascal(key.SchemaName)))).ToArray();
        OpenNested("Logical names of the alternate keys.", "Keys");
        foreach (var (key, name) in named)
        {
            _writer.Line($"public const string {name} = {StringLiteral.Quote(key.LogicalName)};");
        }

        _writer.Close();
        foreach (var (key, name) in named)
        {
            WriteKeyReference(key, name);
        }
    }

    private void WriteKeyReference(KeyMetadata key, string name)
    {
        var properties = _plan.Properties.ToDictionary(property => property.Attribute.LogicalName);
        var columns = key.Attributes.Select(logicalName => properties[logicalName]).ToArray();
        var parameters = columns.Select(column => $"{ClrTypes[column.Attribute.Type].TrimEnd('?')} @{column.Attribute.LogicalName}");
        _writer.Line()
            .Line($"/// <summary>Creates a reference to the row with the given values of the alternate key <c>{key.LogicalName}</c>.</summary>")
            .Open($"public static {Sdk.Namespace}EntityReference ReferenceBy{name}({string.Join(", ", parameters)})")
            .Line($"var keys = new {Sdk.Namespace}KeyAttributeCollection();");
        foreach (var column in columns)
        {
            _writer.Line($"keys.Add(Fields.{column.Name}, @{column.Attribute.LogicalName});");
        }

        _writer.Line($"return new {Sdk.Namespace}EntityReference(EntityLogicalName, keys);").Close();
    }

    private void WriteProperty(PropertyPlan property)
    {
        var attribute = property.Attribute;
        var label = MetadataNames.Label(attribute.DisplayName, _language) ?? attribute.SchemaName;
        var writable = attribute.IsValidForCreate || attribute.IsValidForUpdate;
        _writer.Line($"/// <summary>{CSharpNames.Xml(label)} (column <c>{attribute.LogicalName}</c>).</summary>")
            .Line($"/// <remarks>{Remarks(attribute)}</remarks>");
        if (property.Enum is { } enumPlan)
        {
            WriteChoice(property, enumPlan, writable);
        }
        else if (attribute.LogicalName == _table.PrimaryIdAttribute)
        {
            WriteAccessors(property.Name, ClrTypes[attribute.Type], property.Name, "Id = value.GetValueOrDefault();");
        }
        else
        {
            WriteAccessors(property.Name, ClrTypes[attribute.Type], property.Name, writable ? $"SetAttributeValue(Fields.{property.Name}, value);" : null);
        }
    }

    private void WriteChoice(PropertyPlan property, EnumPlan enumPlan, bool writable)
    {
        var type = property.Attribute.Type == AttributeType.MultiSelect
            ? $"global::System.Collections.Generic.IReadOnlyList<{enumPlan.Name}>"
            : enumPlan.Name + "?";
        _writer.Open($"public {type} {property.Name}")
            .Line($"get {{ return {enumPlan.ConverterName}.FromSdk({property.RawName}); }}");
        if (writable)
        {
            _writer.Line($"set {{ {property.RawName} = {enumPlan.ConverterName}.ToSdk(value); }}");
        }

        _writer.Close()
            .Line()
            .Line($"/// <summary>The value of <see cref=\"{property.Name}\"/> as the SDK type, including options that the enum does not know.</summary>");
        WriteAccessors(property.RawName!, ClrTypes[property.Attribute.Type], property.Name, writable ? $"SetAttributeValue(Fields.{property.Name}, value);" : null);
    }

    private void WriteAccessors(string name, string type, string field, string? setter)
    {
        _writer.Line($"[{Sdk.Namespace}AttributeLogicalName(Fields.{field})]")
            .Open($"public {type} {name}")
            .Line($"get {{ return GetAttributeValue<{type}>(Fields.{field}); }}");
        if (setter is not null)
        {
            _writer.Line($"set {{ {setter} }}");
        }

        _writer.Close();
    }

    private static string Remarks(AttributeMetadata attribute)
    {
        string?[] parts =
        [
            "Type " + MetadataNames.Json(attribute.Type),
            attribute.MaxLength is { } maxLength ? "max length " + maxLength.ToString(CultureInfo.InvariantCulture) : null,
            attribute.Precision is { } precision ? "precision " + precision.ToString(CultureInfo.InvariantCulture) : null,
            attribute.DateTimeBehavior is { } behavior ? "behavior " + MetadataNames.Json(behavior) : null,
            "required level " + MetadataNames.Json(attribute.RequiredLevel),
            attribute.IsCustom ? "custom" : null,
            "valid for " + Validity(attribute),
        ];
        return string.Join("; ", parts.OfType<string>()) + ".";
    }

    private static string Validity(AttributeMetadata attribute)
    {
        string?[] operations =
        [
            attribute.IsValidForCreate ? "create" : null,
            attribute.IsValidForUpdate ? "update" : null,
            attribute.IsValidForRead ? "read" : null,
        ];
        var valid = operations.OfType<string>().ToArray();
        return valid.Length == 0 ? "nothing" : string.Join(", ", valid);
    }
}
