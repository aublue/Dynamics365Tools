// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>Every key exists in every language.</summary>
public sealed class MissingTranslationRule : II18nRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources)
    {
        var all = sources.Resources.SelectMany(I18nSources.KeysOf).Distinct().Order(StringComparer.Ordinal).ToArray();
        return sources.Resources.SelectMany(resource => all
            .Except(I18nSources.KeysOf(resource), StringComparer.Ordinal)
            .Select(key => new Diagnostic(
                DiagnosticCodes.I18nMissingTranslation,
                $"Key \"{key}\" is missing in language \"{resource.Language}\".",
                resource.File)));
    }
}
