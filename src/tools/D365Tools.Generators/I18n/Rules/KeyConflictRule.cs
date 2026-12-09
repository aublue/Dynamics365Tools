// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.I18n.Rules;

/// <summary>A key cannot be a text and a group of keys at the same time, for example <c>a.b</c> and <c>a.b.c</c>.</summary>
public sealed class KeyConflictRule : II18nRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(I18nSources sources) =>
        sources.Resources.SelectMany(CheckResource);

    private static IEnumerable<Diagnostic> CheckResource(LanguageResource resource)
    {
        var keys = I18nSources.KeysOf(resource);
        var groups = new HashSet<string>(keys.SelectMany(GroupsOf), StringComparer.Ordinal);
        return keys
            .Where(groups.Contains)
            .Select(key => new Diagnostic(
                DiagnosticCodes.I18nKeyConflict,
                $"Key \"{key}\" is a text and a group of other keys in language \"{resource.Language}\".",
                resource.File));
    }

    private static IEnumerable<string> GroupsOf(string key)
    {
        for (var index = key.IndexOf('.', StringComparison.Ordinal); index >= 0; index = key.IndexOf('.', index + 1))
        {
            yield return key[..index];
        }
    }
}
