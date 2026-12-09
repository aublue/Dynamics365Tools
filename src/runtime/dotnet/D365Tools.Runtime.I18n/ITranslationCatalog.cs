// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Source of translated templates, looked up by language and key. Backend catalogs are generated C# code
/// compiled into the assembly; they never read files at run time.
/// </summary>
public interface ITranslationCatalog
{
    /// <summary>Looks up the template of <paramref name="key"/> in exactly one language (no fallback).</summary>
    /// <param name="language">A lower-case language tag, for example <c>de</c> or <c>de-at</c>.</param>
    /// <param name="key">The key.</param>
    /// <param name="text">The template with <c>{name}</c> placeholders when found.</param>
    /// <returns><see langword="true"/> when the catalog has the key in that language.</returns>
    bool TryGetTemplate(string language, TranslationKey key, [NotNullWhen(true)] out string? text);
}
