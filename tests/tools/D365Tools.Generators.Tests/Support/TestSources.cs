// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.I18n;
using D365Tools.Generators.I18n.Rules;

namespace D365Tools.Generators.Tests.Support;

/// <summary>Builds flattened sources: <c>Resource("en", "a.b=Text", ...)</c>.</summary>
internal static class TestSources
{
    public static LanguageResource Resource(string language, params string[] texts) =>
        new(language, $"i18n/{language}.json", texts.Select(Parse).ToArray());

    public static I18nSources Of(params LanguageResource[] resources) => new(resources);

    private static ResourceText Parse(string entry)
    {
        var separator = entry.IndexOf('=', System.StringComparison.Ordinal);
        return new ResourceText(entry[..separator], entry[(separator + 1)..]);
    }
}
