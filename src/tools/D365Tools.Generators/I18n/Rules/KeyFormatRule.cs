// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>
/// Keys have at least two segments; each segment starts with a lower-case ASCII letter followed by ASCII letters
/// or digits (camelCase), and no segment repeats its parent. These rules keep generated C# and TypeScript names
/// valid and unique: C# nests one class per segment, TypeScript joins the segments with <c>_</c>. The first
/// segment must not be the name of the generated C# keys class (error CS0542: a member cannot have the name of
/// its enclosing type).
/// </summary>
public sealed class KeyFormatRule : II18nRule
{
    private static readonly Regex Segment = new("^[a-z][A-Za-z0-9]*$", RegexOptions.None, TimeSpan.FromSeconds(1));

    private readonly string? _keysClass;

    /// <summary>Creates the rule.</summary>
    /// <param name="keysClass">The name of the generated C# keys class, or <see langword="null"/> without C# output.</param>
    public KeyFormatRule(string? keysClass = null)
    {
        _keysClass = keysClass;
    }

    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources)
    {
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in sources.Resources)
        {
            foreach (var key in I18nSources.KeysOf(resource).Where(reported.Add))
            {
                var problem = FindProblem(key);
                if (problem is not null)
                {
                    yield return new Diagnostic(DiagnosticCodes.I18nInvalidKey, problem, resource.File);
                }
            }
        }
    }

    private string? FindProblem(string key)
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

        if (_keysClass is not null && string.Equals(PascalCase(segments[0]), _keysClass, StringComparison.Ordinal))
        {
            return $"Key \"{key}\" starts with the segment \"{segments[0]}\", which generated C# would name like its keys class \"{_keysClass}\" (CS0542); rename the segment or the class.";
        }

        var repeated = segments.Skip(1).Where((segment, index) => segment == segments[index]).FirstOrDefault();
        return repeated is null
            ? null
            : $"Key \"{key}\" repeats the segment \"{repeated}\" directly below itself, which generated C# cannot express.";
    }

    private static string PascalCase(string segment) => char.ToUpperInvariant(segment[0]) + segment[1..];
}
