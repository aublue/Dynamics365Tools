// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.ConfigData.Environment;

/// <summary>The records and associations of the schema tables in an environment.</summary>
internal sealed class EnvironmentData
{
    /// <summary>Gets all records by table and id.</summary>
    public Dictionary<string, Dictionary<Guid, Entity>> Rows { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the ids of the records the filter selects, by table.</summary>
    public Dictionary<string, HashSet<Guid>> Scope { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the ids by <c>updateCompare</c> values, for tables that have them.</summary>
    public Dictionary<string, Dictionary<string, Guid>> Keys { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the associations by relationship.</summary>
    public Dictionary<string, HashSet<(Guid From, Guid To)>> Pairs { get; } = new(StringComparer.Ordinal);

    /// <summary>Reads the environment.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="reader">The reader.</param>
    /// <returns>The data.</returns>
    /// <exception cref="D365Exception">Two records have the same <c>updateCompare</c> values.</exception>
    public static async Task<EnvironmentData> LoadAsync(ResolvedSchema schema, EnvironmentReader reader)
    {
        var data = new EnvironmentData();
        foreach (var table in schema.Tables)
        {
            var rows = (await reader.RowsAsync(table)).ToDictionary(row => row.Id);
            var filtered = table.Filter.Count == 0 ? null : await reader.IdsAsync(table);
            data.Rows[table.Name] = rows;
            data.Scope[table.Name] = rows.Keys.Where(id => filtered?.Contains(id) ?? true).ToHashSet();
            data.Keys[table.Name] = Index(table, rows.Values);
            foreach (var relationship in table.ManyToMany)
            {
                data.Pairs[relationship.Name] = (await reader.PairsAsync(relationship)).ToHashSet();
            }
        }

        return data;
    }

    /// <summary>Gets the comparable text of a field of a record.</summary>
    /// <param name="row">The record.</param>
    /// <param name="column">The field.</param>
    /// <returns>The text, or <see langword="null"/> when the field is empty.</returns>
    public static string? Current(Entity row, SchemaColumn column) =>
        ValueCodec.Encode(row.Attributes.TryGetValue(column.Name, out var value) ? value : null)?.Comparable;

    /// <summary>Builds the text of <c>updateCompare</c> values.</summary>
    /// <param name="table">The table.</param>
    /// <param name="value">Gets the comparable text of a key field, or <see langword="null"/> when it is empty.</param>
    /// <returns>The text, or <see langword="null"/> when a key field is empty.</returns>
    public static string? KeyText(SchemaTable table, Func<SchemaColumn, string?> value)
    {
        var parts = table.Key.Select(column => (column.Name, Value: value(column))).ToList();
        return parts.Exists(part => part.Value is null) ? null : string.Join(", ", parts.Select(part => part.Name + "=" + part.Value));
    }

    private static Dictionary<string, Guid> Index(SchemaTable table, IEnumerable<Entity> rows)
    {
        var index = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var row in table.Key.Count == 0 ? Enumerable.Empty<Entity>() : rows)
        {
            var key = KeyText(table, column => Current(row, column));
            if (key is not null && !index.TryAdd(key, row.Id))
            {
                throw new D365Exception(ConfigDataErrorKeys.DuplicateKey, new TranslationArgument("table", table.Name), new TranslationArgument("key", key));
            }
        }

        return index;
    }
}
