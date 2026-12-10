// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.ConfigData.Schema;
using Microsoft.Xrm.Sdk;

namespace D365Tools.ConfigData.Values;

/// <summary>A field value in the form of the data file.</summary>
/// <param name="Value">The text of the <c>value</c> attribute.</param>
/// <param name="LookupEntity">The target table of a lookup (<c>lookupentity</c>).</param>
/// <param name="LookupName">The primary name of the lookup target (<c>lookupentityname</c>); informational.</param>
internal sealed record CmtValue(string Value, string? LookupEntity = null, string? LookupName = null)
{
    /// <summary>Gets the text that decides equality: the value and, for lookups, the target table.</summary>
    public string Comparable => LookupEntity is null ? Value : LookupEntity + ":" + Value;
}

/// <summary>
/// Converts between SDK values and the text of the data file: invariant culture, decimals without trailing zeros,
/// dates in UTC with seven fraction digits, yes/no as <c>True</c>/<c>False</c>, multi-select choices sorted between
/// <c>-1</c> sentinels and ids in lower case.
/// </summary>
internal static class ValueCodec
{
    private const string DateTimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    private static readonly Dictionary<Type, Func<object, string>> Encoders = new()
    {
        [typeof(string)] = value => (string)value,
        [typeof(int)] = value => ((int)value).ToString(CultureInfo.InvariantCulture),
        [typeof(long)] = value => ((long)value).ToString(CultureInfo.InvariantCulture),
        [typeof(decimal)] = value => Normalize((decimal)value),
        [typeof(double)] = value => ((double)value).ToString(CultureInfo.InvariantCulture),
        [typeof(bool)] = value => (bool)value ? "True" : "False",
        [typeof(Guid)] = value => ((Guid)value).ToString(),
        [typeof(Money)] = value => Normalize(((Money)value).Value),
        [typeof(OptionSetValue)] = value => ((OptionSetValue)value).Value.ToString(CultureInfo.InvariantCulture),
        [typeof(OptionSetValueCollection)] = value => Choices((OptionSetValueCollection)value),
        [typeof(DateTime)] = value => Utc((DateTime)value).ToString(DateTimeFormat, CultureInfo.InvariantCulture),
    };

    private static readonly Dictionary<CmtType, Func<string, object>> Decoders = new()
    {
        [CmtType.String] = text => text,
        [CmtType.Guid] = text => Guid.Parse(text),
        [CmtType.EntityReference] = text => Guid.Parse(text),
        [CmtType.Number] = text => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
        [CmtType.BigInt] = text => long.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
        [CmtType.Decimal] = text => ParseDecimal(text),
        [CmtType.Float] = text => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
        [CmtType.Money] = text => new Money(ParseDecimal(text)),
        [CmtType.Bool] = text => bool.Parse(text),
        [CmtType.DateTime] = text => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
        [CmtType.OptionSetValue] = text => Option(text),
        [CmtType.State] = text => Option(text),
        [CmtType.Status] = text => Option(text),
        [CmtType.OptionSetValueCollection] = text => ParseChoices(text),
    };

    /// <summary>Converts an SDK value into its file form.</summary>
    /// <param name="value">The SDK value.</param>
    /// <returns>The file value; <see langword="null"/> when the value is empty.</returns>
    public static CmtValue? Encode(object? value) => value switch
    {
        null => null,
        EntityReference reference => new CmtValue(reference.Id.ToString(), reference.LogicalName, reference.Name),
        _ => new CmtValue(Encoders[value.GetType()](value)),
    };

    /// <summary>Converts the text of a file value into its SDK value; lookups give their id.</summary>
    /// <param name="column">The field.</param>
    /// <param name="text">The text.</param>
    /// <param name="value">The SDK value.</param>
    /// <returns>Whether the text fits the field type.</returns>
    public static bool TryDecode(SchemaColumn column, string text, out object? value)
    {
        try
        {
            value = Decoders[column.Type](text);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            value = null;
            return false;
        }
    }

    /// <summary>Gets the normal text of a file value, so that values written by other tools compare equal.</summary>
    /// <param name="column">The field.</param>
    /// <param name="value">The file value; it must fit the field.</param>
    /// <returns>The normal text.</returns>
    public static string Normal(SchemaColumn column, CmtValue value)
    {
        TryDecode(column, value.Value, out var decoded);
        return column.IsLookup ? value.LookupEntity + ":" + decoded : Encode(decoded)!.Value;
    }

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static string Normalize(decimal value) => (value / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    private static decimal ParseDecimal(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static OptionSetValue Option(string text) => new(int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture));

    private static string Choices(OptionSetValueCollection value) =>
        "[" + string.Join(",", value.Select(option => option.Value).Order().Prepend(-1).Append(-1).Select(number => number.ToString(CultureInfo.InvariantCulture))) + "]";

    private static OptionSetValueCollection ParseChoices(string text)
    {
        if (text.Length < 2 || text[0] != '[' || text[^1] != ']')
        {
            throw new FormatException();
        }

        var numbers = text[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(number => int.Parse(number, NumberStyles.Integer, CultureInfo.InvariantCulture));
        return new OptionSetValueCollection(numbers.Where(number => number != -1).Select(number => new OptionSetValue(number)).ToList());
    }
}
