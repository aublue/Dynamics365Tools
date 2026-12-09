// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Tools;

/// <summary>Typed, validated access to the JSON arguments of a tool call; violations become tool errors.</summary>
internal sealed class ToolArguments
{
    private readonly Dictionary<string, JsonElement> _values = new(StringComparer.Ordinal);

    public ToolArguments(IEnumerable<KeyValuePair<string, JsonElement>>? values)
    {
        foreach (var (name, value) in values ?? [])
        {
            _values[name] = value;
        }
    }

    /// <summary>Returns whether the argument is present and not JSON null.</summary>
    public bool Has(string name) => Find(name) is not null;

    public string? OptionalString(string name) => Find(name) is { } value ? Text(value, name) : null;

    public string RequiredString(string name) => OptionalString(name) ?? throw Missing(name);

    public Guid RequiredGuid(string name) =>
        Guid.TryParse(RequiredString(name), out var id) ? id : throw Invalid(name);

    public bool Flag(string name) => Find(name) switch
    {
        null => false,
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        _ => throw Invalid(name),
    };

    public int? OptionalPositiveInt(string name)
    {
        if (Find(name) is not { } value)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number > 0
            ? number
            : throw Invalid(name);
    }

    /// <summary>A non-empty array of non-blank strings.</summary>
    public IReadOnlyList<string> RequiredStrings(string name)
    {
        var value = Find(name) ?? throw Missing(name);
        var items = Array(value, name).Select(item => Text(item, name)).ToList();
        return items.Count > 0 ? items : throw Missing(name);
    }

    /// <summary>An optional array of objects; empty when absent.</summary>
    public IReadOnlyList<JsonElement> OptionalObjects(string name) =>
        Find(name) is { } value
            ? [.. Array(value, name).Select(item => item.ValueKind == JsonValueKind.Object ? item : throw Invalid(name))]
            : [];

    public static D365Exception Missing(string name) =>
        new(McpErrorKeys.ArgumentMissing, new TranslationArgument("argument", name));

    public static D365Exception Invalid(string name) =>
        new(McpErrorKeys.ArgumentInvalid, new TranslationArgument("argument", name));

    private JsonElement? Find(string name) =>
        _values.TryGetValue(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static string Text(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : throw Invalid(name);

    private static JsonElement.ArrayEnumerator Array(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : throw Invalid(name);
}
