// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>
/// A key may occur only once per language after flattening, for example not as <c>"a.b"</c> and as
/// <c>"a": { "b" }</c>.
/// </summary>
public sealed class DuplicateKeyRule : II18nRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources) =>
        sources.Resources.SelectMany(resource => resource.Texts
            .GroupBy(text => text.Key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .Select(key => new Diagnostic(
                DiagnosticCodes.I18nDuplicateKey,
                $"Key \"{key}\" is defined more than once in language \"{resource.Language}\".",
                resource.File)));
}
