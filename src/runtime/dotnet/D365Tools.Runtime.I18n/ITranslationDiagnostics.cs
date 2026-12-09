// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.I18n;

/// <summary>Receives notifications about missing translations, for example to write them to a trace log.</summary>
public interface ITranslationDiagnostics
{
    /// <summary>
    /// Called when <paramref name="key"/> exists neither in the requested language nor in one of its base languages.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="requestedLanguage">The normalized requested language.</param>
    /// <param name="usedLanguage">The fallback language that supplied the text, or null when the key itself was used.</param>
    void TranslationMissing(TranslationKey key, string requestedLanguage, string? usedLanguage);
}
