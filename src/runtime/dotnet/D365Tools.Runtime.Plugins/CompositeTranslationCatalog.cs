// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Plugins;

/// <summary>Looks a text up in the project's catalog first, then in the runtime's own catalog.</summary>
internal sealed class CompositeTranslationCatalog : ITranslationCatalog
{
    private readonly ITranslationCatalog _first;
    private readonly ITranslationCatalog _second;

    public CompositeTranslationCatalog(ITranslationCatalog first, ITranslationCatalog second)
    {
        _first = Guard.NotNull(first);
        _second = Guard.NotNull(second);
    }

    public bool TryGetTemplate(string language, TranslationKey key, [NotNullWhen(true)] out string? text)
    {
        return _first.TryGetTemplate(language, key, out text) || _second.TryGetTemplate(language, key, out text);
    }
}
