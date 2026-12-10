// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Writes;

/// <summary>
/// Converts a JSON value to the SDK value of a column type. JSON null clears a column. Text: string; whole numbers and
/// choices: integer (choices must be a known option when the options are known); decimal, double and money: number;
/// yes/no: boolean; dates: ISO 8601 string (UTC unless an offset is given); unique identifiers: string; lookups:
/// <c>{"table", "id"}</c> or, for single-target lookups, the id string; multi-select choices: integer array. Images,
/// files and other types are not writable.
/// </summary>
internal static class ValueConverter
{
    private static readonly Dictionary<string, Func<JsonElement, ColumnInfo, AccessPolicy, object?>> Converters = new(StringComparer.Ordinal)
    {
        ["string"] = (value, _, _) => Text(value),
        ["memo"] = (value, _, _) => Text(value),
        ["integer"] = (value, _, _) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null,
        ["bigInt"] = (value, _, _) => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null,
        ["decimal"] = (value, _, _) => Decimal(value),
        ["money"] = (value, _, _) => Decimal(value) is { } amount ? new Money(amount) : null,
        ["double"] = (value, _, _) => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : null,
        ["boolean"] = (value, _, _) => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null,
        ["dateTime"] = (value, _, _) => Date(value),
        ["uniqueIdentifier"] = (value, _, _) => Id(value),
        ["picklist"] = (value, column, _) => Choice(value, column) is { } choice ? new OptionSetValue(choice) : null,
        ["state"] = (value, column, _) => Choice(value, column) is { } choice ? new OptionSetValue(choice) : null,
        ["status"] = (value, column, _) => Choice(value, column) is { } choice ? new OptionSetValue(choice) : null,
        ["multiSelect"] = (value, column, _) => Choices(value, column),
        ["lookup"] = Reference,
        ["customer"] = Reference,
        ["owner"] = Reference,
    };

    /// <summary>Converts a value.</summary>
    /// <param name="column">The column.</param>
    /// <param name="value">The JSON value.</param>
    /// <param name="access">The access policy (lookup targets must be allowed tables).</param>
    /// <returns>The SDK value; null clears the column.</returns>
    /// <exception cref="D365Exception">
    /// <see cref="McpErrorKeys.ColumnTypeNotWritable"/>, <see cref="McpErrorKeys.ValueTypeMismatch"/> or
    /// <see cref="McpErrorKeys.TableDenied"/> for a lookup target.
    /// </exception>
    public static object? Convert(ColumnInfo column, JsonElement value, AccessPolicy access)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(access);
        var converter = Converters.GetValueOrDefault(column.Type) ?? throw new D365Exception(
            McpErrorKeys.ColumnTypeNotWritable,
            new TranslationArgument("column", column.Name),
            new TranslationArgument("type", column.Type));
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return converter(value, column, access) ?? throw Mismatch(column);
    }

    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal? Decimal(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) ? number : null;

    private static DateTime? Date(JsonElement value) =>
        Text(value) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.UtcDateTime
            : null;

    private static Guid? Id(JsonElement value) => Text(value) is { } text && Guid.TryParse(text, out var id) ? id : null;

    private static int? Choice(JsonElement value, ColumnInfo column) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && IsOption(column, number) ? number : null;

    private static bool IsOption(ColumnInfo column, int number) =>
        column.Options is not { } options || options.Any(option => option.Value == number);

    private static OptionSetValueCollection? Choices(JsonElement value, ColumnInfo column)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var choices = value.EnumerateArray().Select(item => Choice(item, column)).ToList();
        return choices.Any(choice => choice is null) ? null : [.. choices.Select(choice => new OptionSetValue(choice!.Value))];
    }

    private static EntityReference? Reference(JsonElement value, ColumnInfo column, AccessPolicy access)
    {
        var (table, id) = value.ValueKind == JsonValueKind.Object ? (Property(value, "table"), Property(value, "id")) : (SingleTarget(column), value);
        if (Text(table) is not { } name || Id(id) is not Guid guid || !IsTarget(column, name))
        {
            return null;
        }

        access.EnsureTable(name);
        return new EntityReference(name.ToLowerInvariant(), guid);
    }

    private static JsonElement Property(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) ? property : default;

    private static JsonElement SingleTarget(ColumnInfo column) =>
        column.Targets is [var only] ? JsonSerializer.SerializeToElement(only) : default;

    private static bool IsTarget(ColumnInfo column, string table) =>
        column.Targets is not { } targets || targets.Contains(table, StringComparer.OrdinalIgnoreCase);

    private static D365Exception Mismatch(ColumnInfo column) =>
        new(McpErrorKeys.ValueTypeMismatch, new TranslationArgument("column", column.Name), new TranslationArgument("type", column.Type));
}
