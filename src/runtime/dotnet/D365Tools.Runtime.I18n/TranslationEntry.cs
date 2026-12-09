// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.I18n;

/// <summary>One template of a catalog.</summary>
/// <param name="Language">The language tag, for example <c>de</c>.</param>
/// <param name="Key">The key.</param>
/// <param name="Template">The template with <c>{name}</c> placeholders.</param>
public readonly record struct TranslationEntry(string Language, TranslationKey Key, string Template);
