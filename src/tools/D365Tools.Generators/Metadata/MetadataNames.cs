// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D365Tools.Generators.Metadata;

/// <summary>Name formats and label selection shared by the snapshot checks and the output modules.</summary>
public static class MetadataNames
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly Regex LogicalName = new(@"^[a-z][a-z0-9_]*\z", RegexOptions.None, Timeout);
    private static readonly Regex SchemaName = new(@"^[A-Za-z][A-Za-z0-9_]*\z", RegexOptions.None, Timeout);

    /// <summary>Checks a logical name: lower-case ASCII letters, digits and <c>_</c>, starting with a letter.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    public static bool IsLogicalName(string name) => LogicalName.IsMatch(name);

    /// <summary>Checks a schema or unique name: ASCII letters, digits and <c>_</c>, starting with a letter.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    public static bool IsSchemaName(string name) => SchemaName.IsMatch(name);

    /// <summary>Returns the name an enum value has in snapshot files, for messages and documentation comments.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The JSON name.</returns>
    public static string Json<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonSerializer.Serialize(value, SnapshotReader.Options).Trim('"');

    /// <summary>Picks the label of a language, or the label of the lowest LCID when that language is missing.</summary>
    /// <param name="labels">The labels by LCID.</param>
    /// <param name="language">The preferred LCID.</param>
    /// <returns>The label, or <see langword="null"/> when there is none.</returns>
    public static string? Label(IReadOnlyDictionary<int, string> labels, int language)
    {
        if (labels.TryGetValue(language, out var label))
        {
            return label;
        }

        return labels.OrderBy(pair => pair.Key).Select(pair => pair.Value).FirstOrDefault();
    }
}
