// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using D365Tools.Alm;
using D365Tools.ConfigData;
using D365Tools.Connection;
using D365Tools.Registration;
using D365Tools.Runtime.I18n;
using D365Tools.Scaffolding;

namespace D365Tools.Cli;

/// <summary>The English texts of the CLI, the connection component, the registration manifest and the ALM commands, loaded from embedded resources.</summary>
internal static class EnglishCatalog
{
    private const string Language = "en";

    /// <summary>Creates the translator; the CLI only speaks English.</summary>
    /// <returns>The translator.</returns>
    public static ITranslator CreateTranslator() =>
        new Translator(new InMemoryTranslationCatalog(Entries()), new FixedLanguage());

    /// <summary>Reads the embedded JSON texts of both assemblies.</summary>
    /// <returns>The entries.</returns>
    public static IReadOnlyList<TranslationEntry> Entries() =>
    [
        .. Read(typeof(EnglishCatalog).Assembly, "D365Tools.Cli.i18n.en.json"),
        .. Read(typeof(ConnectionErrorKeys).Assembly, "D365Tools.Connection.i18n.en.json"),
        .. Read(typeof(RegistrationErrorKeys).Assembly, "D365Tools.Registration.i18n.en.json"),
        .. Read(typeof(AlmErrorKeys).Assembly, "D365Tools.Alm.i18n.en.json"),
        .. Read(typeof(ScaffoldErrorKeys).Assembly, "D365Tools.Scaffolding.i18n.en.json"),
        .. Read(typeof(ConfigDataErrorKeys).Assembly, "D365Tools.ConfigData.i18n.en.json"),
        .. Read(typeof(Solutions.Customizing.CustomizingErrorKeys).Assembly, "D365Tools.Solutions.i18n.en.json"),
    ];

    private static List<TranslationEntry> Read(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var document = JsonDocument.Parse(stream);
        return Flatten(document.RootElement, string.Empty)
            .Select(pair => new TranslationEntry(Language, new TranslationKey(pair.Key), pair.Text))
            .ToList();
    }

    private static IEnumerable<(string Key, string Text)> Flatten(JsonElement element, string prefix) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().SelectMany(property =>
                Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name))
            : [(prefix, element.GetString()!)];

    private sealed class FixedLanguage : ILanguageProvider
    {
        public string? GetLanguage() => Language;
    }
}
