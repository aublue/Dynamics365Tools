// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;

namespace D365Tools.Runtime.I18n.Tests;

/// <summary>Hand-written stand-in for generated key constants.</summary>
internal static class TestKeys
{
    public static readonly TranslationKey Required = new("validation.required");
    public static readonly TranslationKey TooLong = new("validation.too_long");
    public static readonly TranslationKey Regional = new("regional");
    public static readonly TranslationKey Unknown = new("does.not.exist");
}

/// <summary>Hand-written stand-in for a generated catalog: plain switches, no files, no reflection.</summary>
internal sealed class TestCatalog : ITranslationCatalog
{
    public bool TryGetTemplate(string language, TranslationKey key, [NotNullWhen(true)] out string? text)
    {
        text = language switch
        {
            "en" => English(key.Value),
            "de" => German(key.Value),
            "de-at" => Austrian(key.Value),
            _ => null,
        };
        return text is not null;
    }

    private static string? English(string key) => key switch
    {
        "validation.required" => "{field} is required.",
        "validation.too_long" => "{field} is too long (max. {max}).",
        "regional" => "English",
        _ => null,
    };

    private static string? German(string key) => key switch
    {
        "validation.required" => "{field} ist ein Pflichtfeld.",
        "regional" => "Deutsch",
        _ => null,
    };

    private static string? Austrian(string key) => key switch
    {
        "regional" => "Österreichisch",
        _ => null,
    };
}
