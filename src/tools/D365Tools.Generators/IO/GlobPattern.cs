// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text;
using System.Text.RegularExpressions;

namespace D365Tools.Generators.IO;

/// <summary>
/// A file glob for paths with <c>/</c> separators: <c>**</c> matches any number of directories, <c>*</c> any
/// characters within one segment and <c>?</c> one character. Matching is case-sensitive.
/// </summary>
public sealed class GlobPattern
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private readonly Regex _regex;

    /// <summary>Creates the pattern.</summary>
    /// <param name="pattern">The glob, for example <c>src/**/*.cs</c>.</param>
    public GlobPattern(string pattern)
    {
        _regex = new Regex(ToRegex(pattern), RegexOptions.CultureInvariant, Timeout);
    }

    /// <summary>Checks a relative path.</summary>
    /// <param name="relativePath">The path with <c>/</c> separators.</param>
    /// <returns><see langword="true"/> when the path matches.</returns>
    public bool IsMatch(string relativePath) => _regex.IsMatch(relativePath);

    private static string ToRegex(string pattern)
    {
        var builder = new StringBuilder("^");
        var index = 0;
        while (index < pattern.Length)
        {
            index = AppendToken(builder, pattern, index);
        }

        return builder.Append('$').ToString();
    }

    private static int AppendToken(StringBuilder builder, string pattern, int index)
    {
        if (string.CompareOrdinal(pattern, index, "**/", 0, 3) == 0)
        {
            builder.Append("(?:.*/)?");
            return index + 3;
        }

        if (string.CompareOrdinal(pattern, index, "**", 0, 2) == 0)
        {
            builder.Append(".*");
            return index + 2;
        }

        builder.Append(pattern[index] switch
        {
            '*' => "[^/]*",
            '?' => "[^/]",
            _ => Regex.Escape(pattern[index].ToString()),
        });
        return index + 1;
    }
}
