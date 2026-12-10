// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;

namespace D365Tools.Mcp.Metadata;

/// <summary>What kind of values a column holds, as far as filter checks are concerned.</summary>
internal enum ValueKind
{
    /// <summary>Unknown type: no checks.</summary>
    Any,

    /// <summary>Text.</summary>
    Text,

    /// <summary>Whole numbers, including choice values.</summary>
    Integer,

    /// <summary>Decimal, floating point and money.</summary>
    Number,

    /// <summary>Yes/no.</summary>
    Boolean,

    /// <summary>Date and time.</summary>
    DateTime,

    /// <summary>Lookups and unique identifiers.</summary>
    Guid,

    /// <summary>Multi-select choices.</summary>
    MultiSelect,

    /// <summary>Image and file columns, which cannot be filtered.</summary>
    Unfilterable,
}

/// <summary>Which filter operators and values fit which column types.</summary>
internal static class ColumnTypes
{
    private static readonly Dictionary<string, ValueKind> Kinds = new(StringComparer.Ordinal)
    {
        ["string"] = ValueKind.Text,
        ["memo"] = ValueKind.Text,
        ["integer"] = ValueKind.Integer,
        ["bigInt"] = ValueKind.Integer,
        ["picklist"] = ValueKind.Integer,
        ["state"] = ValueKind.Integer,
        ["status"] = ValueKind.Integer,
        ["decimal"] = ValueKind.Number,
        ["double"] = ValueKind.Number,
        ["money"] = ValueKind.Number,
        ["boolean"] = ValueKind.Boolean,
        ["dateTime"] = ValueKind.DateTime,
        ["lookup"] = ValueKind.Guid,
        ["customer"] = ValueKind.Guid,
        ["owner"] = ValueKind.Guid,
        ["uniqueIdentifier"] = ValueKind.Guid,
        ["multiSelect"] = ValueKind.MultiSelect,
        ["image"] = ValueKind.Unfilterable,
        ["file"] = ValueKind.Unfilterable,
    };

    private static readonly HashSet<string> TextOperators = new(StringComparer.Ordinal)
    {
        "like", "not-like", "begins-with", "not-begin-with", "ends-with", "not-end-with",
    };

    private static readonly HashSet<string> OrderedOperators = new(StringComparer.Ordinal) { "gt", "ge", "lt", "le" };

    private static readonly HashSet<string> MultiSelectOperators = new(StringComparer.Ordinal) { "contain-values", "not-contain-values" };

    private static readonly HashSet<ValueKind> Unordered = [ValueKind.Boolean, ValueKind.Guid, ValueKind.MultiSelect];

    private static readonly HashSet<string> ValueOperators = new(StringComparer.Ordinal) { "eq", "ne", "gt", "ge", "lt", "le", "in", "not-in" };

    private static readonly HashSet<string> BooleanValues = new(StringComparer.OrdinalIgnoreCase) { "0", "1", "true", "false" };

    /// <summary>Returns the value kind of a type name.</summary>
    /// <param name="type">The type name.</param>
    /// <returns>The kind; <see cref="ValueKind.Any"/> for unknown types.</returns>
    public static ValueKind KindOf(string type) => Kinds.GetValueOrDefault(type, ValueKind.Any);

    /// <summary>Returns whether a FetchXML operator can be used with a column type.</summary>
    /// <param name="fetchOperator">The FetchXML operator.</param>
    /// <param name="kind">The value kind of the column.</param>
    /// <returns><see langword="true"/> when it fits or cannot be judged.</returns>
    public static bool OperatorFits(string fetchOperator, ValueKind kind)
    {
        if (kind == ValueKind.Unfilterable)
        {
            return false;
        }

        if (TextOperators.Contains(fetchOperator))
        {
            return kind is ValueKind.Text or ValueKind.Any;
        }

        if (MultiSelectOperators.Contains(fetchOperator))
        {
            return kind is ValueKind.MultiSelect or ValueKind.Any;
        }

        return !OrderedOperators.Contains(fetchOperator) || !Unordered.Contains(kind);
    }

    /// <summary>Returns whether the values of an operator are checked against the column type.</summary>
    /// <param name="fetchOperator">The FetchXML operator.</param>
    /// <returns><see langword="true"/> for comparison and list operators.</returns>
    public static bool ChecksValues(string fetchOperator) => ValueOperators.Contains(fetchOperator);

    /// <summary>Returns whether a FetchXML value text fits a column type.</summary>
    /// <param name="value">The value text.</param>
    /// <param name="kind">The value kind of the column.</param>
    /// <returns><see langword="true"/> when it fits or cannot be judged.</returns>
    public static bool ValueFits(string value, ValueKind kind) => kind switch
    {
        ValueKind.Integer => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        ValueKind.Number => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
        ValueKind.Boolean => BooleanValues.Contains(value),
        ValueKind.DateTime => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _),
        ValueKind.Guid => System.Guid.TryParse(value, out _),
        _ => true,
    };
}
