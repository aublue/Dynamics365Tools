// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Reads a Web API row into an <see cref="Entity"/> the way the SDK returns it: lookups (<c>_x_value</c> with the
/// <c>lookuplogicalname</c> annotation) become <see cref="EntityReference"/>s with their name, choices
/// <see cref="OptionSetValue"/>s, money <see cref="Money"/>, columns of linked tables (<c>alias.column</c>)
/// <see cref="AliasedValue"/>s, formatted values go to <see cref="Entity.FormattedValues"/> and the ETag to
/// <see cref="Entity.RowVersion"/>. Null columns are left out, like the SDK does.
/// </summary>
internal static class EntityJsonReader
{
    private const string FormattedSuffix = "@OData.Community.Display.V1.FormattedValue";
    private const string LookupSuffix = "@Microsoft.Dynamics.CRM.lookuplogicalname";
    private const string MultiSelectTypeName = "MultiSelectPicklistType";

    private static readonly Dictionary<AttributeTypeCode, Func<JsonValue, object>> Readers = new()
    {
        [AttributeTypeCode.Picklist] = value => new OptionSetValue(value.GetValue<int>()),
        [AttributeTypeCode.State] = value => new OptionSetValue(value.GetValue<int>()),
        [AttributeTypeCode.Status] = value => new OptionSetValue(value.GetValue<int>()),
        [AttributeTypeCode.Money] = value => new Money(value.GetValue<decimal>()),
        [AttributeTypeCode.Integer] = value => value.GetValue<int>(),
        [AttributeTypeCode.BigInt] = value => value.GetValue<long>(),
        [AttributeTypeCode.Decimal] = value => value.GetValue<decimal>(),
        [AttributeTypeCode.Double] = value => value.GetValue<double>(),
        [AttributeTypeCode.Boolean] = value => value.GetValue<bool>(),
        [AttributeTypeCode.Uniqueidentifier] = value => Guid.Parse(value.GetValue<string>()),
        [AttributeTypeCode.DateTime] = value => DateTime.Parse(value.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
    };

    /// <summary>Reads a row.</summary>
    /// <param name="row">The JSON row.</param>
    /// <param name="table">The shape of its table.</param>
    /// <param name="linked">The shapes of linked tables by alias.</param>
    /// <returns>The entity.</returns>
    public static Entity Read(JsonObject row, TableShape table, IReadOnlyDictionary<string, TableShape> linked)
    {
        var entity = new Entity(table.Name);
        foreach (var (key, node) in row)
        {
            if (string.Equals(key, "@odata.etag", StringComparison.Ordinal))
            {
                entity.RowVersion = Etag(node);
            }
            else if (key.IndexOf('@', StringComparison.Ordinal) < 0 && node is JsonValue value)
            {
                ReadColumn(entity, row, key, value, table, linked);
            }
            else if (ManagedProperty(node) is { } managed)
            {
                entity[key] = managed;
            }
        }

        return entity;
    }

    /// <summary>
    /// A managed property (<c>iscustomizable</c>, <c>canbedeleted</c> ...), which the Web API writes as an object with
    /// <c>Value</c>, <c>CanBeChanged</c> and <c>ManagedPropertyLogicalName</c>; null for any other value.
    /// </summary>
    /// <param name="node">The JSON value.</param>
    /// <returns>The property, or null.</returns>
    internal static BooleanManagedProperty? ManagedProperty(JsonNode? node) =>
        node is JsonObject { } item && item.ContainsKey("ManagedPropertyLogicalName") && item["Value"] is JsonValue flag
            ? new BooleanManagedProperty(flag.GetValue<bool>()) { CanBeChanged = (item["CanBeChanged"] as JsonValue)?.GetValue<bool>() ?? false }
            : null;

    /// <summary>The row version of an ETag: <c>W/"1234"</c> becomes <c>1234</c>.</summary>
    /// <param name="node">The ETag.</param>
    /// <returns>The row version.</returns>
    internal static string? Etag(JsonNode? node) =>
        (node as JsonValue)?.GetValue<string>() is { } etag ? etag.Replace("W/", string.Empty, StringComparison.Ordinal).Trim('"') : null;

    private static void ReadColumn(Entity entity, JsonObject row, string key, JsonValue node, TableShape table, IReadOnlyDictionary<string, TableShape> linked)
    {
        var column = ColumnName(key);
        var dot = column.IndexOf('.', StringComparison.Ordinal);
        if (Text(row, key + FormattedSuffix) is { } formatted)
        {
            entity.FormattedValues[column] = formatted;
        }

        if (dot >= 0)
        {
            var shape = linked.GetValueOrDefault(column[..dot]);
            var name = column[(dot + 1)..];
            entity[column] = new AliasedValue(shape?.Name ?? column[..dot], name, Value(row, key, node, shape?.Column(name)));
            return;
        }

        var value = Value(row, key, node, table.Column(column));
        entity[column] = value;
        if (string.Equals(column, table.PrimaryId, StringComparison.Ordinal) && value is Guid id)
        {
            entity.Id = id;
        }
    }

    private static string ColumnName(string key) =>
        key.StartsWith('_') && key.EndsWith("_value", StringComparison.Ordinal) ? key[1..^6] : key;

    private static string? Text(JsonObject row, string key) => (row[key] as JsonValue)?.GetValue<string>();

    private static object Value(JsonObject row, string key, JsonValue node, ColumnShape? column)
    {
        if (Text(row, key + LookupSuffix) is { } target)
        {
            return new EntityReference(target, Guid.Parse(node.GetValue<string>())) { Name = Text(row, key + FormattedSuffix) };
        }

        if (column is { TypeName: MultiSelectTypeName })
        {
            return new OptionSetValueCollection([.. node.GetValue<string>().Split(',').Select(text => new OptionSetValue(int.Parse(text, CultureInfo.InvariantCulture)))]);
        }

        return column is not null && Readers.TryGetValue(column.Type, out var read) ? read(node) : Primitive(node);
    }

    private static object Primitive(JsonValue node) => node.GetValueKind() switch
    {
        JsonValueKind.True or JsonValueKind.False => node.GetValue<bool>(),
        JsonValueKind.Number => int.TryParse(node.ToJsonString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : (object)node.GetValue<decimal>(),
        _ => node.GetValue<string>(),
    };
}
