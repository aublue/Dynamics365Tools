// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Safeguards;

namespace D365Tools.Mcp.Metadata;

/// <summary>What a table description contains besides names, types and keys.</summary>
/// <param name="Columns">Only these columns (logical names); null for all.</param>
/// <param name="IncludeOptions">Adds the values of choice columns.</param>
/// <param name="IncludeRelationships">Adds the relationships.</param>
internal sealed record DescribeOptions(IReadOnlyCollection<string>? Columns = null, bool IncludeOptions = false, bool IncludeRelationships = false);

/// <summary>
/// The compact JSON description of a table shared by <c>describe_table</c> and the schema resource. Empty and
/// default values are left out; columns the access policy denies are never listed. When the response budget is
/// exceeded, columns are dropped from the end and <c>omittedColumns</c> says how many.
/// </summary>
internal static class SchemaFormatter
{
    /// <summary>Describes a table within the response budget.</summary>
    /// <param name="table">The detailed table.</param>
    /// <param name="access">The access policy.</param>
    /// <param name="options">What to include.</param>
    /// <param name="budget">The response budget.</param>
    /// <returns>The description and whether columns were dropped.</returns>
    public static (JsonObject Payload, bool Truncated) Describe(TableInfo table, AccessPolicy access, DescribeOptions options, ResponseBudget budget)
    {
        var columns = table.Columns
            .Where(column => options.Columns is null || options.Columns.Contains(column.Name))
            .Where(column => !access.IsColumnDenied(table.Name, column.Name))
            .Select(column => (JsonNode)Column(column, options.IncludeOptions))
            .ToList();
        var (payload, taken) = budget.Shape(columns, count => Envelope(table, columns, count, options), 0);
        return (payload, taken < columns.Count);
    }

    /// <summary>Describes a table summary for the schema index.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The entry.</returns>
    public static JsonObject Summary(TableInfo table)
    {
        var entry = new JsonObject { ["table"] = table.Name };
        Add(entry, "displayName", table.DisplayName);
        Add(entry, "entitySet", table.EntitySet);
        return entry;
    }

    private static JsonObject Envelope(TableInfo table, List<JsonNode> columns, int count, DescribeOptions options)
    {
        var payload = Summary(table);
        Add(payload, "primaryId", table.PrimaryId);
        Add(payload, "primaryName", table.PrimaryName);
        payload["columns"] = new JsonArray([.. columns.Take(count).Select(column => column.DeepClone())]);
        if (count < columns.Count)
        {
            payload["omittedColumns"] = columns.Count - count;
            payload["truncated"] = true;
        }

        if (table.Keys.Count > 0)
        {
            payload["keys"] = new JsonArray([.. table.Keys.Select(key => new JsonObject { ["name"] = key.Name, ["columns"] = Names(key.Columns) })]);
        }

        if (options.IncludeRelationships)
        {
            payload["relationships"] = new JsonArray([.. table.Relationships.Select(Relationship)]);
        }

        return payload;
    }

    private static JsonObject Column(ColumnInfo column, bool includeOptions)
    {
        var entry = new JsonObject { ["name"] = column.Name, ["type"] = column.Type };
        Add(entry, "displayName", column.DisplayName);
        Add(entry, "required", column.Required);
        if (column.ReadOnly)
        {
            entry["readOnly"] = true;
        }

        if (column.Targets is { Count: > 0 } targets)
        {
            entry["targets"] = Names(targets);
        }

        Add(entry, "optionSet", column.OptionSet);
        if (includeOptions && column.Options is { } options)
        {
            entry["options"] = Options(options);
        }

        return entry;
    }

    /// <summary>The values of a choice as JSON.</summary>
    /// <param name="options">The values.</param>
    /// <returns>The array of <c>{value, label}</c>.</returns>
    public static JsonArray Options(IEnumerable<ChoiceOption> options) =>
        new([.. options.Select(Option)]);

    /// <summary>One choice value as JSON.</summary>
    /// <param name="option">The value.</param>
    /// <returns><c>{value, label}</c>.</returns>
    public static JsonObject Option(ChoiceOption option)
    {
        var entry = new JsonObject { ["value"] = option.Value };
        Add(entry, "label", option.Label);
        return entry;
    }

    private static JsonObject Relationship(RelationshipInfo relationship)
    {
        var entry = new JsonObject { ["name"] = relationship.Name, ["kind"] = relationship.Kind, ["table"] = relationship.Table };
        Add(entry, "column", relationship.Column);
        return entry;
    }

    private static JsonArray Names(IEnumerable<string> names) => new([.. names.Select(name => (JsonNode)JsonValue.Create(name))]);

    private static void Add(JsonObject target, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            target[name] = value;
        }
    }
}
