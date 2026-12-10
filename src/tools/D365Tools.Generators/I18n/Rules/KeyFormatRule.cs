// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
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
                var problem = KeyFormat.FindProblem(key, _keysClass);
                if (problem is not null)
                {
                    yield return new Diagnostic(DiagnosticCodes.I18nInvalidKey, problem, resource.File);
                }
            }
        }
    }
}
