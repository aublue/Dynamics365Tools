// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace D365Tools.Cli;

/// <summary>The JSON conventions of every <c>--json</c> output: one compact line, camelCase, no null properties.</summary>
internal static class CliJson
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    /// <summary>Serializes a result or error model.</summary>
    /// <typeparam name="T">The model type.</typeparam>
    /// <param name="model">The model.</param>
    /// <returns>The JSON text.</returns>
    public static string Serialize<T>(T model) => JsonSerializer.Serialize(model, _options);

    /// <summary>Names an enum value the way profiles do: camelCase.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The name.</returns>
    public static string Name<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
