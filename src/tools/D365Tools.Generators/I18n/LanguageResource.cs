// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Generators.I18n;

/// <summary>One flattened text of a resource file.</summary>
/// <param name="Key">The dot-joined key.</param>
/// <param name="Text">The template.</param>
public sealed record ResourceText(string Key, string Text);

/// <summary>The flattened content of one language file, in document order.</summary>
/// <param name="Language">The language tag.</param>
/// <param name="File">The file path relative to the configuration directory.</param>
/// <param name="Texts">The texts, including duplicates, in document order.</param>
public sealed record LanguageResource(string Language, string File, IReadOnlyList<ResourceText> Texts);
