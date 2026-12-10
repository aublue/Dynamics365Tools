// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>The format rules of translation keys, shared by <see cref="KeyFormatRule"/> and the scaffolding commands.</summary>
public static class KeyFormat
{
    private static readonly Regex Segment = new("^[a-z][A-Za-z0-9]*$", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>Checks a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="keysClass">The name of the generated C# keys class, or <see langword="null"/> without C# output.</param>
    /// <returns>A description of the first problem, or <see langword="null"/> when the key is valid.</returns>
    public static string? FindProblem(string key, string? keysClass)
    {
        var segments = key.Split('.');
        if (segments.Length < 2)
        {
            return $"Key \"{key}\" needs at least two segments, for example \"app.{key}\".";
        }

        var invalid = Array.Find(segments, segment => !Segment.IsMatch(segment));
        if (invalid is not null)
        {
            return $"Key \"{key}\" has the invalid segment \"{invalid}\"; segments start with a lower-case letter and contain only letters and digits.";
        }

        if (keysClass is not null && string.Equals(PascalCase(segments[0]), keysClass, StringComparison.Ordinal))
        {
            return $"Key \"{key}\" starts with the segment \"{segments[0]}\", which generated C# would name like its keys class \"{keysClass}\" (CS0542); rename the segment or the class.";
        }

        var repeated = segments.Skip(1).Where((segment, index) => segment == segments[index]).FirstOrDefault();
        return repeated is null
            ? null
            : $"Key \"{key}\" repeats the segment \"{repeated}\" directly below itself, which generated C# cannot express.";
    }

    private static string PascalCase(string segment) => char.ToUpperInvariant(segment[0]) + segment[1..];
}
