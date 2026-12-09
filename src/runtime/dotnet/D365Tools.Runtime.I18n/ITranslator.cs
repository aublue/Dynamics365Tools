// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.I18n;

/// <summary>Produces user-facing text from keys and placeholder values.</summary>
public interface ITranslator
{
    /// <summary>Translates into the language of the current user, which is resolved only now.</summary>
    /// <param name="key">The key.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <returns>The text, or the key itself when no language has it.</returns>
    string Translate(TranslationKey key, TranslationArguments arguments);

    /// <summary>Translates into <paramref name="language"/>, falling back to its base languages and the fallback language.</summary>
    /// <param name="language">The language tag, for example <c>de-AT</c>; null or blank means the fallback language.</param>
    /// <param name="key">The key.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <returns>The text, or the key itself when no language has it.</returns>
    string Translate(string? language, TranslationKey key, TranslationArguments arguments);
}
