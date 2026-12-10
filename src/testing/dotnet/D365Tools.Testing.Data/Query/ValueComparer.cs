// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Globalization;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Query;

/// <summary>
/// Compares column values the way queries do: lookups by id, choices by value, money by amount, text without case,
/// and text arguments (as in FetchXml) converted to the type of the column value.
/// </summary>
internal static class ValueComparer
{
    public static object? Normalize(object? value)
    {
        return value switch
        {
            EntityReference reference => reference.Id,
            OptionSetValue option => option.Value,
            Money money => money.Value,
            Enum choice => Convert.ToInt32(choice, CultureInfo.InvariantCulture),
            _ => value,
        };
    }

    public static bool AreEqual(object? left, object? right)
    {
        var a = Normalize(left);
        var b = Normalize(right);
        return a is not null && b is not null && Compare(a, b) == 0;
    }

    /// <summary>Compares two normalized, non-null values.</summary>
    public static int Compare(object left, object right)
    {
        if (IsNumber(left) && IsNumber(right))
        {
            return Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
        }

        if (left is string text)
        {
            return string.Compare(text, Convert.ToString(right, CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        }

        return Comparer.Default.Compare(left, Coerce(right, left.GetType()));
    }

    private static bool IsNumber(object value)
    {
        return value is int or long or decimal or double;
    }

    private static object Coerce(object value, Type target)
    {
        if (value is not string text)
        {
            return value;
        }

        if (target == typeof(Guid))
        {
            return Guid.Parse(text);
        }

        if (target == typeof(bool))
        {
            return text == "1" || (text != "0" && bool.Parse(text));
        }

        return target == typeof(DateTime)
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)
            : Convert.ChangeType(text, target, CultureInfo.InvariantCulture);
    }
}
