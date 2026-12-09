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
/// uses. The shape is documented in the generated file itself (see <see cref="ShapeDescription"/>); it is the
/// contract the TypeScript translation runtime consumes.
/// </summary>
public sealed class TypeScriptI18nModule : IGeneratorModule, IKeyReferenceNaming
{
    /// <summary>The comment block that documents the generated shape.</summary>
    public static readonly IReadOnlyList<string> ShapeDescription =
    [
        "// Shape: every key is one exported constant named after the key with \".\" replaced by \"_\"",
        "// (greeting.hello -> greeting_hello), so tree shaking drops unused texts. Each constant is a",
        "// GeneratedText: { key, texts: { <language>: template } }. Its TParams type parameter lists the",
        "// {name} placeholders; it exists at compile time only. Use TextParams<typeof greeting_hello> for the",
        "// values a text needs. The first entry of `languages` is the default and fallback language.",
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
            : "{ " + string.Join("; ", key.Placeholders.Select(name => $"readonly {name}: TextParamValue")) + " }";

    private string Module(I18nModel model)
    {
        var writer = new CodeWriter(2);
        foreach (var line in ShapeDescription)
        {
            writer.Line(line);
        }

        var languages = string.Join(", ", model.Languages.Select(StringLiteral.Quote));
        writer.Line()
            .Line("/** Languages of the texts; the first one is the default and fallback language. */")
            .Line($"export const languages = [{languages}] as const;")
            .Line()
            .Line("/** A language of the texts. */")
            .Line("export type Language = (typeof languages)[number];")
            .Line()
            .Line("/** The default and fallback language. */")
            .Line($"export const defaultLanguage: Language = {StringLiteral.Quote(model.DefaultLanguage)};")
            .Line()
            .Line("/** A value for a placeholder. */")
            .Line("export type TextParamValue = string | number | boolean | null;")
            .Line()
            .Line("/** The parameters of a text without placeholders. */")
            .Line("export type NoParams = Readonly<Record<never, never>>;")
            .Line()
            .Line("/** A translatable text: its key and its template in every language. */")
            .Line("export interface GeneratedText<TKey extends string, TParams extends object> {")
            .Indent()
            .Line("readonly key: TKey;")
            .Line("readonly texts: Readonly<Record<Language, string>>;")
            .Line("/** Never set at run time; carries the placeholder types. */")
            .Line("readonly params?: TParams;")
            .Outdent()
            .Line("}")
            .Line()
            .Line("/** The placeholder values that a text needs. */")
            .Line("export type TextParams<TText> = TText extends GeneratedText<string, infer TParams> ? TParams : never;");
        foreach (var key in model.Keys)
        {
            WriteKey(writer, key);
        }

        return writer.ToString();
    }

    private void WriteKey(CodeWriter writer, TextKey key)
    {
        var name = ReferenceName(key.Segments);
        var type = $"GeneratedText<{StringLiteral.Quote(key.Key)}, {ParamsType(key)}>";
        writer.Line()
            .Line(Doc(key.Texts[0].Text))
            .Line($"export const {name}: {type} = {{")
            .Indent()
            .Line($"key: {StringLiteral.Quote(key.Key)},")
            .Line("texts: {")
            .Indent();
        foreach (var text in key.Texts)
        {
            writer.Line($"{StringLiteral.Quote(text.Language)}: {StringLiteral.Quote(text.Text)},");
        }

        writer.Outdent().Line("},").Outdent().Line("};");
    }
}
