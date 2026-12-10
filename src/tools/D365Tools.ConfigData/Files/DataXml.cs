// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Files;

/// <summary>
/// Reads and writes the Configuration Migration data file (<c>data.xml</c>): <c>entities/entity</c> with
/// <c>records/record/field</c> and <c>m2mrelationships/m2mrelationship/targetids/targetid</c>. The writer is
/// deterministic: tables in schema order, records by id, fields by name, associations by relationship and id, UTF-8
/// without byte order mark, LF line ends and no time stamp.
/// </summary>
internal static class DataXml
{
    private static readonly XmlWriterSettings Settings = new()
    {
        Indent = true,
        IndentChars = "  ",
        NewLineChars = "\n",
        NewLineHandling = NewLineHandling.Entitize,
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
    };

    /// <summary>Writes the data file.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="data">The records by table.</param>
    /// <returns>The file text.</returns>
    public static string Write(ResolvedSchema schema, IReadOnlyDictionary<string, TableRecords> data)
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, Settings))
        {
            writer.WriteStartElement("entities");
            writer.WriteAttributeString("xmlns", "xsd", null, "http://www.w3.org/2001/XMLSchema");
            writer.WriteAttributeString("xmlns", "xsi", null, "http://www.w3.org/2001/XMLSchema-instance");
            foreach (var name in schema.FileOrder)
            {
                WriteEntity(writer, data[name]);
            }

            // Disposing the writer closes the root element.
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Reads and checks the data file against the schema.</summary>
    /// <param name="text">The file text.</param>
    /// <param name="path">The path, for errors.</param>
    /// <param name="schema">The schema.</param>
    /// <returns>The records by table; tables the file omits are empty.</returns>
    /// <exception cref="D365Exception">The file does not fit the schema.</exception>
    public static Dictionary<string, TableRecords> Read(string text, string path, ResolvedSchema schema)
    {
        var data = schema.Tables.ToDictionary(table => table.Name, table => new TableRecords(table), StringComparer.Ordinal);
        foreach (var entity in Root(text, path).Elements("entity"))
        {
            var name = SafeXml.Attribute(entity, "name") ?? string.Empty;
            ReadEntity(path, data.GetValueOrDefault(name) ?? throw new D365Exception(ConfigDataErrorKeys.TableUnknown, new TranslationArgument("path", path), new TranslationArgument("table", name)), entity);
        }

        return data;
    }

    private static void ReadEntity(string path, TableRecords records, XElement entity)
    {
        foreach (var record in entity.Element("records")?.Elements("record") ?? [])
        {
            records.Add(Record(path, records.Table, record));
        }

        foreach (var association in entity.Element("m2mrelationships")?.Elements("m2mrelationship") ?? [])
        {
            ReadAssociation(path, records, association);
        }
    }

    private static D365Exception InvalidValue(SchemaTable table, string column, string? row) =>
        new(ConfigDataErrorKeys.InvalidValue, new TranslationArgument("table", table.Name), new TranslationArgument("column", column), new TranslationArgument("row", row ?? string.Empty));

    private static D365Exception Unknown(string path, SchemaTable table, string column) =>
        new(ConfigDataErrorKeys.ColumnUnknown, new TranslationArgument("path", path), new TranslationArgument("table", table.Name), new TranslationArgument("column", column));

    private static XElement Root(string text, string path)
    {
        try
        {
            var root = SafeXml.Parse(text).Root!;
            return root.Name.LocalName == "entities"
                ? root
                : throw new D365Exception(ConfigDataErrorKeys.DataInvalid, new TranslationArgument("path", path), new TranslationArgument("detail", "<" + root.Name.LocalName + ">"));
        }
        catch (XmlException exception)
        {
            throw new D365Exception(ConfigDataErrorKeys.DataInvalid, new TranslationArgument("path", path), new TranslationArgument("detail", exception.Message));
        }
    }

    private static Guid Id(SchemaTable table, string column, string? text) =>
        Guid.TryParse(text, out var id) ? id : throw InvalidValue(table, column, text);

    private static DataRecord Record(string path, SchemaTable table, XElement element)
    {
        var text = SafeXml.Attribute(element, "id");
        var id = Id(table, "id", text);
        var fields = new SortedDictionary<string, CmtValue>(StringComparer.Ordinal);
        foreach (var field in element.Elements("field"))
        {
            var name = SafeXml.Attribute(field, "name") ?? string.Empty;
            if (name != table.PrimaryId)
            {
                var column = table.Column(name) ?? throw Unknown(path, table, name);
                fields[name] = Value(table, column, field, text);
            }
            else if (!Guid.TryParse(SafeXml.Attribute(field, "value"), out var same) || same != id)
            {
                throw InvalidValue(table, name, text);
            }
        }

        return new DataRecord(id, fields);
    }

    private static CmtValue Value(SchemaTable table, SchemaColumn column, XElement field, string? row)
    {
        var value = SafeXml.Attribute(field, "value");
        var target = SafeXml.Attribute(field, "lookupentity");
        var fits = value is not null && ValueCodec.TryDecode(column, value, out _) && (column.IsLookup ? target is not null && column.Targets.Contains(target) : target is null);
        return fits ? new CmtValue(value!, target, SafeXml.Attribute(field, "lookupentityname")) : throw InvalidValue(table, column.Name, row);
    }

    private static void ReadAssociation(string path, TableRecords records, XElement element)
    {
        var name = SafeXml.Attribute(element, "m2mrelationshipname") ?? string.Empty;
        if (!records.Associations.ContainsKey(name))
        {
            throw Unknown(path, records.Table, name);
        }

        var source = Id(records.Table, name, SafeXml.Attribute(element, "sourceid"));
        foreach (var target in element.Element("targetids")?.Elements("targetid") ?? [])
        {
            records.Associate(name, source, Id(records.Table, name, target.Value));
        }
    }

    private static void WriteEntity(XmlWriter writer, TableRecords data)
    {
        writer.WriteStartElement("entity");
        writer.WriteAttributeString("name", data.Table.Name);
        writer.WriteAttributeString("displayname", data.Table.DisplayName);
        writer.WriteStartElement("records");
        foreach (var record in data.Records.Values)
        {
            WriteRecord(writer, data.Table, record);
        }

        writer.WriteEndElement();
        writer.WriteStartElement("m2mrelationships");
        foreach (var relationship in data.Table.ManyToMany)
        {
            foreach (var (source, targets) in data.Associations[relationship.Name])
            {
                WriteAssociation(writer, relationship, source, targets);
            }
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteRecord(XmlWriter writer, SchemaTable table, DataRecord record)
    {
        writer.WriteStartElement("record");
        writer.WriteAttributeString("id", record.Id.ToString());
        var fields = new SortedDictionary<string, CmtValue>(record.Fields.ToDictionary(), StringComparer.Ordinal) { [table.PrimaryId] = new(record.Id.ToString()) };
        foreach (var (name, value) in fields)
        {
            writer.WriteStartElement("field");
            writer.WriteAttributeString("name", name);
            writer.WriteAttributeString("value", value.Value);
            WriteOptional(writer, "lookupentity", value.LookupEntity);
            WriteOptional(writer, "lookupentityname", value.LookupName);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteOptional(XmlWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteAttributeString(name, value);
        }
    }

    private static void WriteAssociation(XmlWriter writer, SchemaRelationship relationship, Guid source, SortedSet<Guid> targets)
    {
        writer.WriteStartElement("m2mrelationship");
        writer.WriteAttributeString("sourceid", source.ToString());
        writer.WriteAttributeString("targetentityname", relationship.OtherTable);
        writer.WriteAttributeString("targetentitynameidfield", relationship.OtherColumn);
        writer.WriteAttributeString("m2mrelationshipname", relationship.Name);
        writer.WriteStartElement("targetids");
        foreach (var target in targets)
        {
            writer.WriteElementString("targetid", target.ToString());
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }
}
