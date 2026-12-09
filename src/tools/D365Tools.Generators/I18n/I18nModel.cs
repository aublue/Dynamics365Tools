// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Generators.I18n;

/// <summary>A validated text key with its templates in every language.</summary>
/// <param name="Key">The dot-joined key, for example <c>greeting.hello</c>.</param>
/// <param name="Segments">The key segments.</param>
/// <param name="Texts">The templates in the order of <see cref="I18nModel.Languages"/>.</param>
/// <param name="Placeholders">The placeholder names, sorted ordinally; identical in every language.</param>
public sealed record TextKey(
    string Key,
    IReadOnlyList<string> Segments,
    IReadOnlyList<LocalizedText> Texts,
    IReadOnlyList<string> Placeholders);

/// <summary>A template in one language.</summary>
/// <param name="Language">The language tag.</param>
/// <param name="Text">The template.</param>
public sealed record LocalizedText(string Language, string Text);

/// <summary>The immutable, validated translation model that output modules consume.</summary>
/// <param name="Languages">The languages; the default language comes first.</param>
/// <param name="Keys">The keys, sorted ordinally.</param>
public sealed record I18nModel(IReadOnlyList<string> Languages, IReadOnlyList<TextKey> Keys)
{
    /// <summary>Gets the default and fallback language.</summary>
    public string DefaultLanguage => Languages[0];
}
