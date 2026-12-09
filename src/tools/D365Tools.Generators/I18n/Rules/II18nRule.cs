// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>One check of the translation sources.</summary>
public interface II18nRule
{
    /// <summary>Checks the sources.</summary>
    /// <param name="sources">The flattened resource files.</param>
    /// <returns>The problems found, in a stable order.</returns>
    IEnumerable<Diagnostic> Check(I18nSources sources);
}

/// <summary>The flattened resource files of all languages.</summary>
/// <param name="Resources">One resource per language; the default language comes first.</param>
public sealed record I18nSources(IReadOnlyList<LanguageResource> Resources)
{
    /// <summary>Gets the resource of the default language.</summary>
    public LanguageResource Default => Resources[0];

    /// <summary>Returns the distinct keys of a resource, sorted ordinally.</summary>
    /// <param name="resource">The resource.</param>
    /// <returns>The keys.</returns>
    public static IReadOnlyList<string> KeysOf(LanguageResource resource) =>
        resource.Texts.Select(text => text.Key).Distinct().Order(StringComparer.Ordinal).ToArray();
}
