// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>
/// Turns metadata names into C# identifiers. Every identifier starts with an upper-case letter or <c>_</c>, so
/// it can never be a C# keyword.
/// </summary>
internal static class CSharpNames
{
    /// <summary>Upper-cases the first character of a schema, logical or unique name.</summary>
    public static string Pascal(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>
    /// Builds an enum member name from a label: the words of the label in Pascal case. A label without letters
    /// or digits yields <c>Value</c> followed by the option value.
    /// </summary>
    public static string FromLabel(string? label, int value)
    {
        var words = new string((label ?? string.Empty).Select(character => char.IsLetterOrDigit(character) ? character : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Pascal);
        var name = string.Concat(words);
        if (name.Length == 0)
        {
            return "Value" + value.ToString(CultureInfo.InvariantCulture).Replace("-", "Minus", StringComparison.Ordinal);
        }

        return char.IsDigit(name[0]) ? "_" + name : name;
    }

    /// <summary>Escapes text for an XML documentation comment on one line.</summary>
    public static string Xml(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .ReplaceLineEndings(" ");
}

/// <summary>Hands out unique identifiers within one C# declaration space.</summary>
internal sealed class NameScope
{
    private readonly HashSet<string> _used;

    /// <summary>Creates a scope in which the given names are already taken.</summary>
    public NameScope(params string[] reserved)
    {
        _used = new HashSet<string>(reserved, StringComparer.Ordinal);
    }

    /// <summary>Returns the name, or the name with the first free suffix <c>_2</c>, <c>_3</c>, ... when it is taken.</summary>
    public string Claim(string name)
    {
        var candidate = name;
        for (var number = 2; !_used.Add(candidate); number++)
        {
            candidate = name + "_" + number.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}
