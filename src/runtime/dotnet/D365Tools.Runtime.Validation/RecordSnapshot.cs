// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// Turns a row into the record snapshot the rules read: a JSON object of column logical name to value. Texts,
/// booleans and numbers stay as they are, money becomes its amount, a choice its number, a multi-select choice an
/// array of numbers, a lookup <c>{"id","logicalName"}</c> (id lower case without braces), an id its text and a date
/// an ISO 8601 text in UTC with milliseconds (<c>2024-05-01T08:30:00.000Z</c>). Columns of other types (files,
/// images, collections) are left out. Columns are written in ordinal order, so equal rows give equal text.
/// </summary>
/// <remarks>
/// This is generic infrastructure that works with any table, like the generic tools: it reads the attribute
/// collection without schema names. Plug-in code passes early-bound rows (<c>GetMerged&lt;T&gt;()</c>).
/// </remarks>
public static class RecordSnapshot
{
    private static readonly Dictionary<Type, Action<StringBuilder, object>> Writers = new Dictionary<Type, Action<StringBuilder, object>>
    {
        [typeof(string)] = (json, value) => WriteString(json, (string)value),
        [typeof(bool)] = (json, value) => json.Append((bool)value ? "true" : "false"),
        [typeof(int)] = (json, value) => json.Append(((int)value).ToString(CultureInfo.InvariantCulture)),
        [typeof(long)] = (json, value) => json.Append(((long)value).ToString(CultureInfo.InvariantCulture)),
        [typeof(decimal)] = (json, value) => json.Append(((decimal)value).ToString(CultureInfo.InvariantCulture)),
        [typeof(double)] = (json, value) => WriteDouble(json, (double)value),
        [typeof(Money)] = (json, value) => json.Append(((Money)value).Value.ToString(CultureInfo.InvariantCulture)),
        [typeof(OptionSetValue)] = (json, value) => json.Append(((OptionSetValue)value).Value.ToString(CultureInfo.InvariantCulture)),
        [typeof(OptionSetValueCollection)] = (json, value) => WriteChoices(json, (OptionSetValueCollection)value),
        [typeof(EntityReference)] = (json, value) => WriteReference(json, (EntityReference)value),
        [typeof(Guid)] = (json, value) => WriteString(json, FormatId((Guid)value)),
        [typeof(DateTime)] = (json, value) => WriteString(json, FormatDate((DateTime)value)),
    };

    /// <summary>Returns the snapshot of a row as JSON.</summary>
    /// <param name="row">The row, for example the merged target and pre-image of an update.</param>
    /// <returns>The JSON object text.</returns>
    public static string ToJson(Entity row)
    {
        Guard.NotNull(row);
        var json = new StringBuilder("{");
        var columns = row.Attributes
            .Where(column => column.Value is null || Writers.ContainsKey(column.Value.GetType()))
            .OrderBy(column => column.Key, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            if (json.Length > 1)
            {
                json.Append(',');
            }

            WriteString(json, column.Key);
            json.Append(':');
            WriteValue(json, column.Value);
        }

        return json.Append('}').ToString();
    }

    private static void WriteValue(StringBuilder json, object? value)
    {
        if (value is null)
        {
            json.Append("null");
            return;
        }

        Writers[value.GetType()](json, value);
    }

    private static void WriteDouble(StringBuilder json, double value)
    {
        // Stryker disable once String : "R" is the default on .NET Core 3.0 and later, where the tests run; net462 needs it to round-trip.
        json.Append(double.IsNaN(value) || double.IsInfinity(value) ? "null" : value.ToString("R", CultureInfo.InvariantCulture));
    }

    private static void WriteChoices(StringBuilder json, OptionSetValueCollection values)
    {
        json.Append('[')
            .Append(string.Join(",", values.Select(option => option.Value.ToString(CultureInfo.InvariantCulture))))
            .Append(']');
    }

    private static void WriteReference(StringBuilder json, EntityReference reference)
    {
        json.Append("{\"id\":");
        WriteString(json, FormatId(reference.Id));
        json.Append(",\"logicalName\":");
        WriteString(json, reference.LogicalName);
        json.Append('}');
    }

    private static string FormatId(Guid id) => id.ToString();

    private static string FormatDate(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    private static void WriteString(StringBuilder json, string? text)
    {
        if (text is null)
        {
            json.Append("null");
            return;
        }

        json.Append('"');
        foreach (var character in text)
        {
            AppendEscaped(json, character);
        }

        json.Append('"');
    }

    private static void AppendEscaped(StringBuilder json, char character)
    {
        if (character == '"' || character == '\\')
        {
            json.Append('\\').Append(character);
        }
        else if (character < ' ')
        {
            json.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
        }
        else
        {
            json.Append(character);
        }
    }
}
