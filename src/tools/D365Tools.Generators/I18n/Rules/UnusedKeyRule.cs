// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>Answers whether code references the generated constant of a key.</summary>
public interface IKeyUsage
{
    /// <summary>Checks a key.</summary>
    /// <param name="key">The dot-joined key.</param>
    /// <returns><see langword="true"/> when a reference file uses the key.</returns>
    bool IsUsed(string key);
}

/// <summary>
/// Every key is referenced by code, except keys below <c>public</c>, which form the contract of the Translate
/// custom API for flows and canvas apps.
/// </summary>
public sealed class UnusedKeyRule : II18nRule
{
    /// <summary>The first segment of keys that are exempt from the check.</summary>
    public const string PublicPrefix = "public.";

    private readonly IKeyUsage _usage;

    /// <summary>Creates the rule.</summary>
    /// <param name="usage">The reference index.</param>
    public UnusedKeyRule(IKeyUsage usage)
    {
        _usage = usage;
    }

    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources) =>
        I18nSources.KeysOf(sources.Default)
            .Where(key => !key.StartsWith(PublicPrefix, StringComparison.Ordinal) && !_usage.IsUsed(key))
            .Select(key => new Diagnostic(
                DiagnosticCodes.I18nUnusedKey,
                $"Key \"{key}\" is not used by any reference file; use its generated constant, remove it, or move it below \"public\" if only the Translate API uses it.",
                sources.Default.File));
}
