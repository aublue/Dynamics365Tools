// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Generators.I18n.Rules;

namespace D365Tools.Generators.I18n;

/// <summary>Names the generated constant of a key as it appears in code that uses it.</summary>
public interface IKeyReferenceNaming
{
    /// <summary>Returns the reference name, for example <c>Greeting.Hello</c> or <c>greeting_hello</c>.</summary>
    /// <param name="segments">The key segments.</param>
    /// <returns>An identifier or a dot-separated member path.</returns>
    string ReferenceName(IReadOnlyList<string> segments);
}

/// <summary>
/// Index of identifiers and member paths in source files. A key counts as used when one of its reference names
/// occurs, also as part of a longer member path such as <c>TextKeys.Greeting.Hello</c>.
/// </summary>
public sealed class ReferenceIndex : IKeyUsage
{
    private static readonly Regex MemberPath = new(
        @"[A-Za-z_$][A-Za-z0-9_$]*(?:\s*\.\s*[A-Za-z_$][A-Za-z0-9_$]*)*",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(10));

    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<IKeyReferenceNaming> _namings;

    /// <summary>Indexes source texts.</summary>
    /// <param name="contents">The contents of the reference files.</param>
    /// <param name="namings">How each output module names a key.</param>
    public ReferenceIndex(IEnumerable<string> contents, IReadOnlyList<IKeyReferenceNaming> namings)
    {
        _namings = namings;
        foreach (var content in contents)
        {
            foreach (Match match in MemberPath.Matches(content))
            {
                AddPaths(match.Value.Split('.').Select(part => part.Trim()).ToArray());
            }
        }
    }

    /// <inheritdoc/>
    public bool IsUsed(string key)
    {
        var segments = key.Split('.');
        return _namings.Any(naming => _names.Contains(naming.ReferenceName(segments)));
    }

    private void AddPaths(string[] parts)
    {
        for (var start = 0; start < parts.Length; start++)
        {
            var path = parts[start];
            _names.Add(path);
            for (var end = start + 1; end < parts.Length; end++)
            {
                path += "." + parts[end];
                _names.Add(path);
            }
        }
    }
}
