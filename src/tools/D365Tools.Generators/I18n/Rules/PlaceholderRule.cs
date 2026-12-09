// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>Every language of a key uses the same placeholders as the default language.</summary>
public sealed class PlaceholderRule : II18nRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources)
    {
        var expected = FirstTexts(sources.Default);
        return sources.Resources.Skip(1).SelectMany(resource => FirstTexts(resource)
            .Where(pair => expected.ContainsKey(pair.Key))
            .Select(pair => (pair.Key, Expected: Describe(expected[pair.Key]), Actual: Describe(pair.Value)))
            .Where(item => item.Expected != item.Actual)
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new Diagnostic(
                DiagnosticCodes.I18nPlaceholderMismatch,
                $"Key \"{item.Key}\" uses the placeholders {item.Actual} in language \"{resource.Language}\" but {item.Expected} in the default language \"{sources.Default.Language}\".",
                resource.File)));
    }

    private static Dictionary<string, string> FirstTexts(LanguageResource resource) =>
        resource.Texts
            .DistinctBy(text => text.Key, StringComparer.Ordinal)
            .ToDictionary(text => text.Key, text => text.Text, StringComparer.Ordinal);

    private static string Describe(string template)
    {
        var names = Placeholders.Find(template);
        return names.Count == 0 ? "(none)" : string.Join(", ", names.Select(name => "{" + name + "}"));
    }
}
