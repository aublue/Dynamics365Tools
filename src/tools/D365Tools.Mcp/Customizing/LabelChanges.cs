// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Customizing;

/// <summary>New texts of one label by language code, checked against the provisioned languages.</summary>
internal sealed class LabelChange
{
    private readonly SortedDictionary<int, string> _texts;

    private LabelChange(SortedDictionary<int, string> texts)
    {
        _texts = texts;
    }

    /// <summary>Gets a value indicating whether the change has no text.</summary>
    public bool IsEmpty => _texts.Count == 0;

    /// <summary>
    /// Reads an object of texts by language code (<c>{"1031": "Größe"}</c>); a missing or null value is an empty change.
    /// </summary>
    /// <param name="value">The JSON value.</param>
    /// <param name="argument">The argument name for errors.</param>
    /// <param name="languages">The provisioned language codes.</param>
    /// <returns>The change.</returns>
    /// <exception cref="D365Exception">Not an object of non-blank texts, or a language that is not provisioned.</exception>
    public static LabelChange Read(JsonElement? value, string argument, IReadOnlyList<int> languages)
    {
        var texts = new SortedDictionary<int, string>();
        if (value is not { ValueKind: not JsonValueKind.Null } json)
        {
            return new LabelChange(texts);
        }

        foreach (var property in json.ValueKind == JsonValueKind.Object ? json.EnumerateObject() : throw ToolArguments.Invalid(argument))
        {
            var language = Language(property.Name, argument, languages);
            texts[language] = property.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.Value.GetString())
                ? property.Value.GetString()!
                : throw ToolArguments.Invalid(argument);
        }

        return new LabelChange(texts);
    }

    /// <summary>The label to send: the current texts with the new ones laid over them (every language, so nothing is lost).</summary>
    /// <param name="current">The current label.</param>
    /// <returns>The label.</returns>
    public Label Apply(Label? current)
    {
        var merged = new SortedDictionary<int, string>();
        foreach (var item in current?.LocalizedLabels ?? [])
        {
            merged[item.LanguageCode] = item.Label;
        }

        foreach (var (language, text) in _texts)
        {
            merged[language] = text;
        }

        var label = new Label();
        foreach (var (language, text) in merged)
        {
            label.LocalizedLabels.Add(new LocalizedLabel(text, language));
        }

        return label;
    }

    /// <summary>The preview: per changed language the current and the new text.</summary>
    /// <param name="current">The current label.</param>
    /// <returns>The preview.</returns>
    public JsonObject Preview(Label? current)
    {
        var preview = new JsonObject();
        foreach (var (language, text) in _texts)
        {
            var entry = new JsonObject();
            if (current?.LocalizedLabels.FirstOrDefault(item => item.LanguageCode == language)?.Label is { } old)
            {
                entry["current"] = old;
            }

            entry["new"] = text;
            preview[CustomizingSupport.Code(language)] = entry;
        }

        return preview;
    }

    private static int Language(string name, string argument, IReadOnlyList<int> languages)
    {
        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var language))
        {
            throw ToolArguments.Invalid(argument);
        }

        return languages.Contains(language)
            ? language
            : throw new D365Exception(
                McpErrorKeys.CustomizingLanguageNotProvisioned,
                new TranslationArgument("language", language),
                new TranslationArgument("languages", string.Join(", ", languages.Select(CustomizingSupport.Code))));
    }
}

/// <summary>Reads JSON properties that may be absent.</summary>
internal static class JsonProperties
{
    /// <summary>Returns a property, or null when it is absent.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null.</returns>
    public static JsonElement? Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : null;

    /// <summary>Returns an integer property.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The property name.</param>
    /// <param name="argument">The argument name for errors.</param>
    /// <returns>The value.</returns>
    public static int Int(JsonElement element, string name, string argument) =>
        Optional(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number)
            ? number
            : throw ToolArguments.Invalid(argument);

    /// <summary>Writes a property name list for previews.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The JSON array.</returns>
    public static JsonArray Array(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode)value)]);

    /// <summary>Checks that values are distinct.</summary>
    /// <param name="values">The values.</param>
    /// <param name="argument">The argument name for errors.</param>
    public static void EnsureDistinct(IReadOnlyCollection<int> values, string argument)
    {
        if (values.Distinct().Count() != values.Count)
        {
            throw ToolArguments.Invalid(argument);
        }
    }
}
