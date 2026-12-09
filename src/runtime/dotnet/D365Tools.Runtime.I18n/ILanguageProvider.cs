// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Supplies the language of the current user. It is called only when a text is actually produced, so an
/// implementation may defer an expensive lookup (for example reading the user settings) until then.
/// </summary>
public interface ILanguageProvider
{
    /// <summary>Returns the language tag of the current user, for example <c>de-AT</c>.</summary>
    /// <returns>The language tag; null or blank means the fallback language.</returns>
    string? GetLanguage();
}
