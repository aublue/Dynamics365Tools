// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace D365Tools.Runtime.I18n;

/// <summary>Settings of a <see cref="Translator"/>.</summary>
public sealed class TranslatorOptions
{
    /// <summary>The project's default and fallback language.</summary>
    public const string DefaultFallbackLanguage = "en";

    /// <summary>Gets the language used when neither the requested language nor its base languages have a key.</summary>
    public string FallbackLanguage { get; init; } = DefaultFallbackLanguage;

    /// <summary>Gets the provider that formats numbers and dates. Defaults to the invariant culture.</summary>
    public IFormatProvider FormatProvider { get; init; } = CultureInfo.InvariantCulture;

    /// <summary>Gets the receiver of missing-translation notifications, if any.</summary>
    public ITranslationDiagnostics? Diagnostics { get; init; }
}
