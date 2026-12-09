// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Generators.I18n;

/// <summary>
/// Finds the <c>{name}</c> placeholders of a template with the rules of the translation runtime: names are ASCII
/// letters, digits and <c>_</c>; <c>{{</c> and <c>}}</c> are literal braces; any other brace is literal text.
/// </summary>
public static class Placeholders
{
    /// <summary>Returns the distinct placeholder names of a template, sorted ordinally.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Find(string template)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var index = 0;
        while (index < template.Length)
        {
            index = Next(template, index, names);
        }

        return names.ToArray();
    }

    private static int Next(string template, int index, SortedSet<string> names)
    {
        if (template[index] != '{')
        {
            return index + 1;
        }

        // "{{" is a literal brace; "}}" needs no handling because a closing brace never starts a placeholder.
        return IsAt(template, index + 1, '{') ? index + 2 : ReadPlaceholder(template, index, names);
    }

    private static int ReadPlaceholder(string template, int start, SortedSet<string> names)
    {
        var end = start + 1;
        while (end < template.Length && IsNameCharacter(template[end]))
        {
            end++;
        }

        if (end == start + 1 || !IsAt(template, end, '}'))
        {
            return start + 1;
        }

        names.Add(template.Substring(start + 1, end - start - 1));
        return end;
    }

    private static bool IsAt(string template, int index, char character) =>
        index < template.Length && template[index] == character;

    private static bool IsNameCharacter(char character) =>
        character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';
}
