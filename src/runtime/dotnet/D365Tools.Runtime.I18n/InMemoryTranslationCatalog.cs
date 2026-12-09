// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Immutable catalog built from a list of entries. Generated catalogs can use it as their store; it is also
/// handy in tests. Language tags are normalized (lower case, hyphens).
/// </summary>
public sealed class InMemoryTranslationCatalog : ITranslationCatalog
{
    private readonly Dictionary<string, Dictionary<TranslationKey, string>> _languages =
        new(StringComparer.Ordinal);

    /// <summary>Creates the catalog.</summary>
    /// <param name="entries">The templates. Each language and key pair may occur once.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> or a template is null.</exception>
    /// <exception cref="ArgumentException">An entry is duplicated or has a blank language.</exception>
    public InMemoryTranslationCatalog(IEnumerable<TranslationEntry> entries)
    {
        foreach (var entry in entries ?? throw new ArgumentNullException(nameof(entries)))
        {
            Add(entry);
        }
    }

    /// <inheritdoc/>
    public bool TryGetTemplate(string language, TranslationKey key, [NotNullWhen(true)] out string? text)
    {
        text = null;
        return _languages.TryGetValue(LanguageChain.Normalize(language), out var texts)
            && texts.TryGetValue(key, out text);
    }

    private void Add(TranslationEntry entry)
    {
        var language = LanguageChain.Normalize(entry.Language);
        if (language.Length == 0)
        {
            throw new ArgumentException("An entry needs a language.", nameof(entry));
        }

        if (!_languages.TryGetValue(language, out var texts))
        {
            texts = new Dictionary<TranslationKey, string>();
            _languages.Add(language, texts);
        }

        // Dictionary.Add rejects a duplicate language and key pair with an ArgumentException.
        texts.Add(entry.Key, entry.Template ?? throw new ArgumentNullException(nameof(entry)));
    }
}
