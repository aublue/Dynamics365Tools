// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Looks up templates along the fallback chain (requested language, its base languages, fallback language,
/// key itself) and fills in placeholders. Stateless apart from its dependencies, so it is thread-safe when they are.
/// </summary>
public sealed class Translator : ITranslator
{
    private readonly ITranslationCatalog _catalog;
    private readonly ILanguageProvider _languageProvider;
    private readonly string _fallbackLanguage;
    private readonly IFormatProvider _formatProvider;
    private readonly ITranslationDiagnostics? _diagnostics;

    /// <summary>Creates a translator.</summary>
    /// <param name="catalog">The templates.</param>
    /// <param name="languageProvider">Resolves the user's language when a text is produced.</param>
    /// <param name="options">Settings; null uses the defaults.</param>
    /// <exception cref="ArgumentNullException">A required argument or option is null.</exception>
    /// <exception cref="ArgumentException">The fallback language is blank.</exception>
    public Translator(ITranslationCatalog catalog, ILanguageProvider languageProvider, TranslatorOptions? options = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _languageProvider = languageProvider ?? throw new ArgumentNullException(nameof(languageProvider));
        var settings = options ?? new TranslatorOptions();
        _fallbackLanguage = LanguageChain.Normalize(settings.FallbackLanguage);
        if (_fallbackLanguage.Length == 0)
        {
            throw new ArgumentException("The fallback language must not be blank.", nameof(options));
        }

        _formatProvider = settings.FormatProvider ?? throw new ArgumentNullException(nameof(options));
        _diagnostics = settings.Diagnostics;
    }

    /// <inheritdoc/>
    public string Translate(TranslationKey key, TranslationArguments arguments) =>
        Translate(_languageProvider.GetLanguage(), key, arguments);

    /// <inheritdoc/>
    public string Translate(string? language, TranslationKey key, TranslationArguments arguments)
    {
        var values = arguments ?? throw new ArgumentNullException(nameof(arguments));
        var requested = LanguageChain.Normalize(language);
        if (requested.Length == 0)
        {
            requested = _fallbackLanguage;
        }

        var chain = LanguageChain.Build(requested, _fallbackLanguage, out var ownCount);
        for (var index = 0; index < chain.Count; index++)
        {
            if (_catalog.TryGetTemplate(chain[index], key, out var template))
            {
                ReportIfFallback(index >= ownCount, key, requested, chain[index]);
                return TemplateFormatter.Format(template, values, _formatProvider);
            }
        }

        _diagnostics?.TranslationMissing(key, requested, null);
        return key.Value;
    }

    private void ReportIfFallback(bool isFallback, TranslationKey key, string requested, string used)
    {
        if (isFallback)
        {
            _diagnostics?.TranslationMissing(key, requested, used);
        }
    }
}
