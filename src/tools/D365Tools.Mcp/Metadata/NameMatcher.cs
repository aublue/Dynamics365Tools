// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Fuzzy name matching: an edit distance that counts a swap of two neighbouring letters as one edit (so
/// <c>nmae</c> is one edit from <c>name</c>), suggestions for mistyped logical names, and a relevance score for
/// metadata search.
/// </summary>
internal static class NameMatcher
{
    /// <summary>The most suggestions returned for an unknown name.</summary>
    public const int MaxSuggestions = 3;

    /// <summary>Counts the edits (insert, delete, replace, swap of neighbours) between two texts, ignoring case.</summary>
    /// <param name="source">The first text.</param>
    /// <param name="target">The second text.</param>
    /// <returns>The distance.</returns>
    public static int Distance(string source, string target)
    {
        var a = source.ToLowerInvariant();
        var b = target.ToLowerInvariant();
        var rows = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            rows[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            rows[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                rows[i, j] = Cell(rows, a, b, i, j);
            }
        }

        return rows[a.Length, b.Length];
    }

    /// <summary>Returns the known names closest to an unknown one, best first.</summary>
    /// <param name="name">The unknown name.</param>
    /// <param name="candidates">The known names.</param>
    /// <returns>Up to <see cref="MaxSuggestions"/> names within the allowed distance.</returns>
    public static IReadOnlyList<string> Suggest(string name, IEnumerable<string> candidates)
    {
        var limit = Math.Max(2, name.Length / 3);
        return [.. candidates
            .Select(candidate => (Candidate: candidate, Distance: Distance(name, candidate)))
            .Where(match => match.Distance <= limit)
            .OrderBy(match => match.Distance)
            .ThenBy(match => match.Candidate, StringComparer.Ordinal)
            .Take(MaxSuggestions)
            .Select(match => match.Candidate)];
    }

    /// <summary>
    /// Scores how well a text matches a search term, from 0 to 1: 1 for equal, 0.9 for a prefix, 0.8 when the text
    /// contains the term, otherwise the edit similarity of the whole text or its best word.
    /// </summary>
    /// <param name="term">The search term.</param>
    /// <param name="text">The logical or display name; null scores 0.</param>
    /// <returns>The score.</returns>
    public static double Score(string term, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var query = term.ToLowerInvariant();
        var candidate = text.ToLowerInvariant();
        if (candidate == query)
        {
            return 1;
        }

        if (candidate.StartsWith(query, StringComparison.Ordinal))
        {
            return 0.9;
        }

        return candidate.Contains(query, StringComparison.Ordinal) ? 0.8 : Similarity(query, candidate);
    }

    private static double Similarity(string query, string candidate)
    {
        string[] words = [candidate, .. candidate.Split([' ', '_', '-', ':'], StringSplitOptions.RemoveEmptyEntries)];
        return words.Max(word => 1.0 - ((double)Distance(query, word) / Math.Max(query.Length, word.Length)));
    }

    private static int Cell(int[,] rows, string a, string b, int i, int j)
    {
        var cost = a[i - 1] == b[j - 1] ? 0 : 1;
        var best = Math.Min(Math.Min(rows[i - 1, j] + 1, rows[i, j - 1] + 1), rows[i - 1, j - 1] + cost);
        var swapped = i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1];
        return swapped ? Math.Min(best, rows[i - 2, j - 2] + 1) : best;
    }
}
