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
/// valid and unique: C# nests one class per segment, TypeScript joins the segments with <c>_</c>.
/// </summary>
public sealed class KeyFormatRule : II18nRule
{
    private static readonly Regex Segment = new("^[a-z][A-Za-z0-9]*$", RegexOptions.None, TimeSpan.FromSeconds(1));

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

    private static string? FindProblem(string key)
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

        var repeated = segments.Skip(1).Where((segment, index) => segment == segments[index]).FirstOrDefault();
        return repeated is null
            ? null
            : $"Key \"{key}\" repeats the segment \"{repeated}\" directly below itself, which generated C# cannot express.";
    }
}
