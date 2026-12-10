// SPDX-License-Identifier: MIT

using System.Collections.Generic;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Maps Dataverse language ids (LCIDs) to language tags. The table matches the TypeScript runtime; unknown ids yield
/// no language, so the fallback language applies.
/// </summary>
public static class LanguageTags
{
    private static readonly Dictionary<int, string> Tags = new Dictionary<int, string>
    {
        [1031] = "de",
        [1033] = "en",
        [1036] = "fr",
        [1040] = "it",
        [1043] = "nl",
        [1046] = "pt-BR",
        [2057] = "en-GB",
        [2070] = "pt-PT",
        [3079] = "de-AT",
        [3082] = "es",
    };

    /// <summary>Returns the tag of a language id, or null when the id is not in the table.</summary>
    /// <param name="lcid">The language id.</param>
    /// <returns>The tag, or null.</returns>
    public static string? FromLcid(int lcid)
    {
        return Tags.TryGetValue(lcid, out var tag) ? tag : null;
    }
}
