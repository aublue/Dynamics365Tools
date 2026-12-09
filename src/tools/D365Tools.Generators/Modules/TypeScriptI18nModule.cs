// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.I18n;
using D365Tools.Generators.IO;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules;

/// <summary>
/// Generates one TypeScript module with one exported constant per key, so bundlers keep only the texts a bundle
/// uses. Each constant is a <c>defineEntry</c> call of the TypeScript translation runtime, so the output is
/// consumed directly by <c>createCatalog</c> and <c>translate</c>; see <see cref="ShapeDescription"/>.
/// </summary>
public sealed class TypeScriptI18nModule : IGeneratorModule, IKeyReferenceNaming
{
    /// <summary>The comment block that documents the generated shape.</summary>
    public static readonly IReadOnlyList<string> ShapeDescription =
    [
        "// Shape: every key is one exported constant named after the key with \".\" replaced by \"_\"",
        "// (greeting.hello -> greeting_hello), created with defineEntry from @d365tools/i18n, so tree shaking",
        "// drops unused texts. The type argument of defineEntry lists the {name} placeholders at compile time;",
        "// pass an entry to translate() from the same package to have them checked. allEntries lists every entry",
        "// for building a full catalog with createCatalog; a bundle that does not use it does not contain it.",
        "// The first entry of `languages` is the default and fallback language.",
    ];

    private readonly TypeScriptOutputConfig _config;

    /// <summary>Creates the module.</summary>
    /// <param name="config">The output settings.</param>
    public TypeScriptI18nModule(TypeScriptOutputConfig config)
    {
        _config = config;
    }

    /// <inheritdoc/>
    public string OutputDirectory => _config.Output;

    /// <inheritdoc/>
    public string ReferenceName(IReadOnlyList<string> segments) => string.Join('_', segments);

    /// <inheritdoc/>
    public IEnumerable<GeneratedFile> Generate(GenerationModel model)
    {
        if (model.I18n is not { } i18n)
        {
            yield break;
        }

        yield return new GeneratedFile(RelativePath.Combine(_config.Output, _config.FileName), Module(i18n));
    }

    private static string Doc(string text) => "/** " + text.Replace("*/", "*\\/").ReplaceLineEndings(" ") + " */";

    private static string ParamsType(TextKey key) =>
        key.Placeholders.Count == 0
            ? "NoParams"
            : "{ " + string.Join("; ", key.Placeholders.Select(name => $"readonly {name}: TranslationValue")) + " }";

    private string Module(I18nModel model)
    {
        var writer = new CodeWriter(2);
        foreach (var line in ShapeDescription)
        {
            writer.Line(line);
        }

        var languages = string.Join(", ", model.Languages.Select(StringLiteral.Quote));
        writer.Line()
            .Line("import {")
            .Indent()
            .Line("defineEntry,")
            .Line("translationKey,")
            .Line("type NoParams,")
            .Line("type TranslationEntry,")
            .Line("type TranslationValue,")
            .Outdent()
            .Line("} from \"@d365tools/i18n\";")
            .Line()
            .Line("/** Languages of the texts; the first one is the default and fallback language. */")
            .Line($"export const languages = [{languages}] as const;")
            .Line()
            .Line("/** A language of the texts. */")
            .Line("export type Language = (typeof languages)[number];")
            .Line()
            .Line("/** The default and fallback language. */")
            .Line($"export const defaultLanguage: Language = {StringLiteral.Quote(model.DefaultLanguage)};");
        foreach (var key in model.Keys)
        {
            WriteKey(writer, key);
        }

        writer.Line()
            .Line("/** Every entry, for building a complete catalog with createCatalog. */")
            .Line("export const allEntries: readonly TranslationEntry[] = [")
            .Indent();
        foreach (var key in model.Keys)
        {
            writer.Line(ReferenceName(key.Segments) + ",");
        }

        return writer.Outdent().Line("];").ToString();
    }

    private void WriteKey(CodeWriter writer, TextKey key)
    {
        var name = ReferenceName(key.Segments);
        writer.Line()
            .Line(Doc(key.Texts[0].Text))
            .Line($"export const {name} = /* @__PURE__ */ defineEntry<{ParamsType(key)}>(")
            .Indent()
            .Line($"/* @__PURE__ */ translationKey({StringLiteral.Quote(key.Key)}),")
            .Line("{")
            .Indent();
        foreach (var text in key.Texts)
        {
            writer.Line($"{StringLiteral.Quote(text.Language)}: {StringLiteral.Quote(text.Text)},");
        }

        writer.Outdent().Line("},").Outdent().Line(");");
    }
}
