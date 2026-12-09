// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Turns placeholder values into text with an explicit format provider. Booleans are lower case and
/// floating-point numbers use the round-trip format, so the output matches the TypeScript implementation.
/// </summary>
internal static class ValueFormatter
{
    public static string Format(object? value, IFormatProvider formatProvider) => value switch
    {
        null => string.Empty,
        string text => text,
        bool flag => flag ? "true" : "false",
        // Stryker disable String : equivalent on net11.0, where the default format already round-trips; "R" is needed on net462.
        double number => number.ToString("R", formatProvider),
        float number => number.ToString("R", formatProvider),
        // Stryker restore String
        IFormattable formattable => formattable.ToString(null, formatProvider),
        _ => value.ToString() ?? string.Empty,
    };
}
