// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using D365Tools.Connection;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Errors;

/// <summary>
/// Turns error keys into the English messages of the server (the server speaks English only). Texts come from the
/// embedded <c>i18n/en.json</c> files of this assembly, of the connection component, of the customizing helpers and of the screenshot browser.
/// </summary>
public sealed class EnglishMessages
{
    private const string Language = "en";

    private readonly Translator _translator;

    // Stryker disable once Block : the only instance is built by the static initializer, before a mutant can be switched on.
    private EnglishMessages(IEnumerable<TranslationEntry> entries)
    {
        _translator = new Translator(new InMemoryTranslationCatalog(entries), new FixedLanguage());
    }

    /// <summary>Gets the messages of the MCP server and the connection component.</summary>
    public static EnglishMessages Default { get; } = new(
    [
        .. Load(typeof(EnglishMessages).Assembly, "D365Tools.Mcp.i18n.en.json"),
        .. Load(typeof(ConnectionErrorKeys).Assembly, "D365Tools.Connection.i18n.en.json"),
        .. Load(typeof(Solutions.Customizing.CustomizingErrorKeys).Assembly, "D365Tools.Solutions.i18n.en.json"),
        .. Load(typeof(Browser.BrowserErrorKeys).Assembly, "D365Tools.Browser.i18n.en.json"),
    ]);

    /// <summary>Formats an error as <c>text (key)</c>.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The message.</returns>
    public string Format(D365Error error) => ErrorMessageFormatter.Format(_translator, error);

    /// <summary>Produces a non-error text.</summary>
    /// <param name="key">The key.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <returns>The text.</returns>
    public string Text(TranslationKey key, params TranslationArgument[] arguments) =>
        _translator.Translate(key, TranslationArguments.Create(arguments));

    internal static List<TranslationEntry> Load(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException(resource);
        using var document = JsonDocument.Parse(stream);
        var entries = new List<TranslationEntry>();
        Flatten(document.RootElement, string.Empty, entries);
        return entries;
    }

    private static void Flatten(JsonElement element, string prefix, List<TranslationEntry> entries)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            entries.Add(new TranslationEntry(Language, new TranslationKey(prefix), element.GetString()!));
            return;
        }

        foreach (var property in element.EnumerateObject())
        {
            Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name, entries);
        }
    }

    private sealed class FixedLanguage : ILanguageProvider
    {
        public string? GetLanguage() => Language;
    }
}
