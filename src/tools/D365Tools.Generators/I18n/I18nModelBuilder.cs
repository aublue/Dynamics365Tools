// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.I18n.Rules;

namespace D365Tools.Generators.I18n;

/// <summary>Builds the model from sources that passed all rules.</summary>
public static class I18nModelBuilder
{
    /// <summary>Builds the model.</summary>
    /// <param name="sources">Valid sources: every key exists exactly once in every language.</param>
    /// <returns>The model with keys sorted ordinally.</returns>
    public static I18nModel Build(I18nSources sources)
    {
        var lookups = sources.Resources
            .Select(resource => resource.Texts.ToDictionary(text => text.Key, text => text.Text, StringComparer.Ordinal))
            .ToArray();
        var keys = I18nSources.KeysOf(sources.Default)
            .Select(key => new TextKey(
                key,
                key.Split('.'),
                sources.Resources.Select((resource, index) => new LocalizedText(resource.Language, lookups[index][key])).ToArray(),
                Placeholders.Find(lookups[0][key])))
            .ToArray();
        return new I18nModel(sources.Resources.Select(resource => resource.Language).ToArray(), keys);
    }
}
