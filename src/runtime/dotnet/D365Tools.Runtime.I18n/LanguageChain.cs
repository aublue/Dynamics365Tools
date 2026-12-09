// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace D365Tools.Runtime.I18n;

/// <summary>Builds the lookup order for a language: the tag itself, its base languages, then the fallback.</summary>
internal static class LanguageChain
{
    /// <summary>Lower-cases the tag, turns underscores into hyphens and trims it.</summary>
    public static string Normalize(string? language) =>
        (language ?? string.Empty).Trim().Replace('_', '-').ToLowerInvariant();

    /// <summary>
    /// Returns, for example, <c>de-at, de, en</c> for <c>de-at</c>. <paramref name="ownCount"/> is the number of
    /// entries that belong to the requested language itself (before the fallback was appended).
    /// </summary>
    public static IReadOnlyList<string> Build(string requested, string fallback, out int ownCount)
    {
        var chain = new List<string>();
        var current = requested;
        while (current.Length > 0)
        {
            chain.Add(current);
            var separator = current.LastIndexOf('-');
            current = current.Substring(0, Math.Max(separator, 0));
        }

        ownCount = chain.Count;
        if (!chain.Contains(fallback))
        {
            chain.Add(fallback);
        }

        return chain;
    }
}
