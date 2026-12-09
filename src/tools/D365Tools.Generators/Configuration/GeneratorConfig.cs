// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace D365Tools.Generators.Configuration;

/// <summary>
/// Content of <c>d365tools.config.json</c>. All paths are relative to the directory of the configuration file.
/// A section that is missing switches its generators off.
/// </summary>
public sealed record GeneratorConfig
{
    /// <summary>The name of the configuration file.</summary>
    public const string FileName = "d365tools.config.json";

    /// <summary>Gets the JSON schema reference; ignored by the generator.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>Gets the translation settings.</summary>
    public I18nConfig? I18n { get; init; }

    /// <summary>Gets the early-bound settings.</summary>
    public EarlyBoundConfig? EarlyBound { get; init; }
}

/// <summary>Translation sources, checks and outputs.</summary>
public sealed record I18nConfig
{
    /// <summary>Gets the directory that holds one <c>&lt;language&gt;.json</c> file per language.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the languages; the default language must be one of them.</summary>
    public IReadOnlyList<string> Languages { get; init; } = ["en", "de"];

    /// <summary>Gets the default and fallback language.</summary>
    public string DefaultLanguage { get; init; } = "en";

    /// <summary>
    /// Gets the globs of the files that use the generated keys, for the unused-key check. A glob starting with
    /// <c>!</c> excludes files. Output folders are never scanned.
    /// </summary>
    public required IReadOnlyList<string> References { get; init; }

    /// <summary>Gets the C# output, if any.</summary>
    public CSharpOutputConfig? CSharp { get; init; }

    /// <summary>Gets the TypeScript output, if any.</summary>
    public TypeScriptOutputConfig? TypeScript { get; init; }
}

/// <summary>Settings of the C# key and catalog output.</summary>
public sealed record CSharpOutputConfig
{
    /// <summary>Gets the output directory; the generator owns it.</summary>
    public required string Output { get; init; }

    /// <summary>Gets the namespace of the generated classes.</summary>
    public required string Namespace { get; init; }

    /// <summary>Gets the name of the class with the key constants.</summary>
    public string KeysClass { get; init; } = "TextKeys";

    /// <summary>Gets the name of the catalog class.</summary>
    public string CatalogClass { get; init; } = "TextCatalog";
}

/// <summary>Settings of the TypeScript output.</summary>
public sealed record TypeScriptOutputConfig
{
    /// <summary>Gets the output directory; the generator owns it.</summary>
    public required string Output { get; init; }

    /// <summary>Gets the file name of the generated module.</summary>
    public string FileName { get; init; } = "texts.ts";
}
