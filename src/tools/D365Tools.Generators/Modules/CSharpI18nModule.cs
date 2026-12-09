// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.I18n;
using D365Tools.Generators.IO;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules;

/// <summary>
/// Generates C# for the translation runtime: a keys class with one nested static class per key segment and a
/// <c>TranslationKey</c> field per key, and a catalog class whose <c>Instance</c> is an
/// <c>ITranslationCatalog</c> with every text. The output only uses C# 7.3 features, so it compiles on net462
/// and net11.0.
/// </summary>
public sealed class CSharpI18nModule : IGeneratorModule, IKeyReferenceNaming
{
    private const string Runtime = "global::D365Tools.Runtime.I18n.";
    private const string GeneratedCode = "[global::System.CodeDom.Compiler.GeneratedCode(\"D365Tools.Generators\", \"1.0.0\")]";
    private readonly CSharpOutputConfig _config;

    /// <summary>Creates the module.</summary>
    /// <param name="config">The output settings.</param>
    public CSharpI18nModule(CSharpOutputConfig config)
    {
        _config = config;
    }

    /// <inheritdoc/>
    public string OutputDirectory => _config.Output;

    /// <inheritdoc/>
    public string ReferenceName(IReadOnlyList<string> segments) => string.Join('.', segments.Select(MemberName));

    /// <inheritdoc/>
    public IEnumerable<GeneratedFile> Generate(GenerationModel model)
    {
        if (model.I18n is not { } i18n)
        {
            yield break;
        }

        yield return new GeneratedFile(FilePath(_config.KeysClass), KeysFile(i18n));
        yield return new GeneratedFile(FilePath(_config.CatalogClass), CatalogFile(i18n));
    }

    private static string MemberName(string segment) => char.ToUpperInvariant(segment[0]) + segment[1..];

    private static string Summary(string text) =>
        "/// <summary>" + text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").ReplaceLineEndings(" ") + "</summary>";

    private string FilePath(string className) => RelativePath.Combine(_config.Output, className + ".g.cs");

    private CodeWriter OpenClass(string summary, string className)
    {
        return new CodeWriter(4)
            .Open("namespace " + _config.Namespace)
            .Line(Summary(summary))
            .Line(GeneratedCode)
            .Open("public static class " + className);
    }

    private string KeysFile(I18nModel model)
    {
        var writer = OpenClass("Translation keys generated from the i18n resource files.", _config.KeysClass);
        WriteMembers(writer, KeyTree.Build(model.Keys));
        return writer.Close().Close().ToString();
    }

    private static void WriteMembers(CodeWriter writer, KeyTree node)
    {
        var first = true;
        foreach (var child in node.Children)
        {
            if (!first)
            {
                writer.Line();
            }

            first = false;
            WriteMember(writer, child);
        }
    }

    private static void WriteMember(CodeWriter writer, KeyTree node)
    {
        var name = MemberName(node.Segment);
        if (node.Key is { } key)
        {
            writer.Line(Summary(key.Texts[0].Text));
            writer.Line($"public static readonly {Runtime}TranslationKey {name} = new {Runtime}TranslationKey({StringLiteral.Quote(key.Key)});");
            return;
        }

        writer.Line($"/// <summary>Keys below <c>{node.Path}</c>.</summary>")
            .Open("public static class " + name);
        WriteMembers(writer, node);
        writer.Close();
    }

    private string CatalogFile(I18nModel model)
    {
        var keysClass = $"global::{_config.Namespace}.{_config.KeysClass}.";
        var writer = OpenClass("Every text of the i18n resource files, as the catalog of a translator.", _config.CatalogClass)
            .Line("/// <summary>The default and fallback language.</summary>")
            .Line($"public const string DefaultLanguage = {StringLiteral.Quote(model.DefaultLanguage)};")
            .Line()
            .Line("/// <summary>Gets the catalog with every text in every language.</summary>")
            .Line($"public static {Runtime}ITranslationCatalog Instance {{ get; }} = new {Runtime}InMemoryTranslationCatalog(CreateEntries());")
            .Line()
            .Open($"private static {Runtime}TranslationEntry[] CreateEntries()")
            .Open($"return new {Runtime}TranslationEntry[]")
;
        foreach (var key in model.Keys)
        {
            var reference = keysClass + ReferenceNameOf(key);
            foreach (var text in key.Texts)
            {
                writer.Line($"new {Runtime}TranslationEntry({StringLiteral.Quote(text.Language)}, {reference}, {StringLiteral.Quote(text.Text)}),");
            }
        }

        return writer.Close(";").Close().Close().Close().ToString();
    }

    private string ReferenceNameOf(TextKey key) => ReferenceName(key.Segments);
}
