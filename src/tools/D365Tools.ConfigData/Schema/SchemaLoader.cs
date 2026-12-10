// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using D365Tools.ConfigData.Files;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Schema;

/// <summary>
/// Reads a Configuration Migration schema (<c>data_schema.xml</c>): <c>entities/entity</c> with <c>name</c>,
/// <c>displayname</c>, <c>primaryidfield</c>, <c>fields/field</c> (<c>name</c>, <c>type</c>, <c>lookupType</c>,
/// <c>updateCompare</c>), <c>relationships/relationship</c> and an optional FetchXML <c>filter</c>. Other attributes
/// (<c>etc</c>, <c>primarynamefield</c>, <c>disableplugins</c>, <c>customfield</c>, <c>entityImportOrder</c>) are kept
/// in the file and not used.
/// </summary>
internal static class SchemaLoader
{
    private static readonly Dictionary<string, CmtType> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["string"] = CmtType.String,
        ["guid"] = CmtType.Guid,
        ["number"] = CmtType.Number,
        ["bigint"] = CmtType.BigInt,
        ["decimal"] = CmtType.Decimal,
        ["float"] = CmtType.Float,
        ["money"] = CmtType.Money,
        ["bool"] = CmtType.Bool,
        ["datetime"] = CmtType.DateTime,
        ["optionsetvalue"] = CmtType.OptionSetValue,
        ["optionsetvaluecollection"] = CmtType.OptionSetValueCollection,
        ["state"] = CmtType.State,
        ["status"] = CmtType.Status,
        ["entityreference"] = CmtType.EntityReference,
    };

    /// <summary>Parses and validates a schema.</summary>
    /// <param name="text">The schema text.</param>
    /// <param name="path">The path, for errors.</param>
    /// <returns>The resolved schema with the tables in import order.</returns>
    /// <exception cref="D365Exception">The schema is not valid.</exception>
    public static ResolvedSchema Parse(string text, string path)
    {
        var root = Root(text, path);
        var tables = root.Elements("entity").Select(Table).ToList();
        var duplicate = tables.GroupBy(table => table.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new D365Exception(ConfigDataErrorKeys.TableDuplicate, new TranslationArgument("table", duplicate.Key));
        }

        var names = tables.Select(table => table.Name).ToHashSet(StringComparer.Ordinal);
        tables = tables.Select(table => WithDependencies(table, names)).ToList();
        return new ResolvedSchema(TableOrder.Sort(tables), tables.Select(table => table.Name).ToList());
    }

    private static D365Exception Invalid(string path, string detail) =>
        new(ConfigDataErrorKeys.SchemaInvalid, new TranslationArgument("path", path), new TranslationArgument("detail", detail));

    private static XElement Root(string text, string path)
    {
        try
        {
            var root = SafeXml.Parse(text).Root!;
            return root.Name.LocalName == "entities" ? root : throw Invalid(path, "<" + root.Name.LocalName + ">");
        }
        catch (XmlException exception)
        {
            throw Invalid(path, exception.Message);
        }
    }

    private static string Required(XElement element, string table, string attribute) =>
        SafeXml.Attribute(element, attribute)
        ?? throw new D365Exception(
            ConfigDataErrorKeys.SchemaAttributeMissing,
            new TranslationArgument("table", table),
            new TranslationArgument("element", element.Name.LocalName),
            new TranslationArgument("attribute", attribute));

    private static SchemaTable Table(XElement entity)
    {
        var name = Required(entity, "entities", "name");
        var primaryId = Required(entity, name, "primaryidfield");
        var fields = Fields(name, entity);
        var id = fields.Find(field => field.Column.Name == primaryId).Column;
        if (id?.Type != CmtType.Guid)
        {
            throw new D365Exception(ConfigDataErrorKeys.PrimaryKeyMissing, new TranslationArgument("table", name), new TranslationArgument("column", primaryId));
        }

        var columns = Sorted(fields.Where(field => field.Column != id).Select(field => field.Column));
        return new SchemaTable
        {
            Name = name,
            DisplayName = SafeXml.Attribute(entity, "displayname") ?? name,
            PrimaryId = primaryId,
            Columns = columns,
            Key = Sorted(fields.Where(field => field.UpdateCompare && field.Column != id).Select(field => field.Column)),
            Filter = FetchFilter.Parse(name, entity.Element("filter")?.Value ?? string.Empty, column => column == primaryId ? id : columns.Find(candidate => candidate.Name == column)),
            ManyToMany = Relationships(name, primaryId, entity),
        };
    }

    private static List<SchemaColumn> Sorted(IEnumerable<SchemaColumn> columns) => columns.OrderBy(column => column.Name, StringComparer.Ordinal).ToList();

    private static List<(SchemaColumn Column, bool UpdateCompare)> Fields(string table, XElement entity)
    {
        var fields = entity.Element("fields")?.Elements("field").Select(field => Field(table, field)).ToList() ?? [];
        var duplicate = fields.GroupBy(field => field.Column.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        return duplicate is null
            ? fields
            : throw new D365Exception(ConfigDataErrorKeys.FieldDuplicate, new TranslationArgument("table", table), new TranslationArgument("column", duplicate.Key));
    }

    private static List<SchemaRelationship> Relationships(string table, string primaryId, XElement entity) =>
        entity.Element("relationships")?.Elements("relationship")
            .Where(relationship => SafeXml.Flag(relationship, "manyToMany"))
            .Select(relationship => Relationship(table, primaryId, relationship))
            .ToList() ?? [];

    private static (SchemaColumn Column, bool UpdateCompare) Field(string table, XElement element)
    {
        var name = Required(element, table, "name");
        var type = Required(element, table, "type");
        if (!Types.TryGetValue(type, out var known))
        {
            throw new D365Exception(
                ConfigDataErrorKeys.FieldUnsupported,
                new TranslationArgument("table", table),
                new TranslationArgument("column", name),
                new TranslationArgument("type", type));
        }

        var targets = SafeXml.Attribute(element, "lookupType")?.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        if (known == CmtType.EntityReference && targets.Length == 0)
        {
            throw new D365Exception(ConfigDataErrorKeys.LookupTargetMissing, new TranslationArgument("table", table), new TranslationArgument("column", name));
        }

        return (new SchemaColumn(name, known, targets), SafeXml.Flag(element, "updateCompare"));
    }

    private static SchemaRelationship Relationship(string table, string primaryId, XElement element)
    {
        var name = Required(element, table, "name");
        var intersect = SafeXml.Attribute(element, "relatedEntityName");
        var other = SafeXml.Attribute(element, "m2mTargetEntity");
        var otherColumn = SafeXml.Attribute(element, "m2mTargetEntityPrimaryKey");
        if (intersect is null || other is null || otherColumn is null || other == table || SafeXml.Flag(element, "isreflexive"))
        {
            throw new D365Exception(ConfigDataErrorKeys.RelationshipInvalid, new TranslationArgument("table", table), new TranslationArgument("relationship", name));
        }

        return new SchemaRelationship(name, intersect, primaryId, other, otherColumn);
    }

    private static SchemaTable WithDependencies(SchemaTable table, HashSet<string> names) => table with
    {
        HardDependencies = Targets(table.Key, names).ToList(),
        SoftDependencies = Targets(table.Columns, names).Where(target => target != table.Name).ToList(),
    };

    private static IEnumerable<string> Targets(IEnumerable<SchemaColumn> columns, HashSet<string> names) =>
        columns.SelectMany(column => column.Targets).Where(names.Contains).Distinct(StringComparer.Ordinal);
}
