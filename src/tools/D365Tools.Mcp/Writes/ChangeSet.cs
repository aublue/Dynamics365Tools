// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Writes;

/// <summary>The checked column values of a create or update.</summary>
/// <param name="Values">The SDK values by logical name.</param>
/// <param name="Preview">The values as given, by logical name, for the preview.</param>
internal sealed record ChangeSet(IReadOnlyDictionary<string, object?> Values, JsonObject Preview)
{
    /// <summary>Gets the names of the changed columns, ordered.</summary>
    public IReadOnlyList<string> Columns => [.. Values.Keys.Order(StringComparer.Ordinal)];

    /// <summary>
    /// Checks every column of <paramref name="values"/> before anything is sent: the access policy first, then that the
    /// column exists (with suggestions), may be set by the operation and that the value fits its type.
    /// </summary>
    /// <param name="table">The table description.</param>
    /// <param name="validator">The metadata validator.</param>
    /// <param name="values">The JSON object of column values.</param>
    /// <param name="access">The access policy.</param>
    /// <param name="update"><see langword="true"/> for an update, else a create.</param>
    /// <returns>The change set.</returns>
    /// <exception cref="D365Exception">The first problem found.</exception>
    public static ChangeSet Build(TableInfo table, QueryValidator validator, JsonElement values, AccessPolicy access, bool update)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(access);
        var converted = new Dictionary<string, object?>(StringComparer.Ordinal);
        var preview = new JsonObject();
        foreach (var property in values.EnumerateObject())
        {
            access.EnsureColumn(table.Name, property.Name);
            var column = validator.Column(table, property.Name);
            EnsureSettable(table, column, update);
            converted[column.Name] = ValueConverter.Convert(column, property.Value, access);
            preview[column.Name] = JsonNode.Parse(property.Value.GetRawText());
        }

        return converted.Count > 0 ? new ChangeSet(converted, preview) : throw ToolArguments.Missing("values");
    }

    /// <summary>Copies the values into a record.</summary>
    /// <param name="entity">The record.</param>
    /// <returns>The record.</returns>
    public Entity Apply(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        foreach (var (name, value) in Values)
        {
            entity[name] = value;
        }

        return entity;
    }

    private static void EnsureSettable(TableInfo table, ColumnInfo column, bool update)
    {
        if (column.ReadOnly || (update ? column.NoUpdate : column.NoCreate))
        {
            throw new D365Exception(
                McpErrorKeys.ColumnReadOnly,
                new TranslationArgument("table", table.Name),
                new TranslationArgument("column", column.Name),
                new TranslationArgument("operation", update ? WriteOperations.Update : WriteOperations.Create));
        }
    }
}

/// <summary>The operation names used in previews, results and the audit log.</summary>
internal static class WriteOperations
{
    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";
    public const string Associate = "associate";
    public const string Disassociate = "disassociate";
}
