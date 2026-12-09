// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Hosting;
using D365Tools.Generators.I18n;
using D365Tools.Generators.Modules;
using D365Tools.Generators.Output;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Modules;

[TestClass]
public sealed class ModuleTests
{
    private static readonly GenerationModel Empty = new(new I18nModel(["en"], []));

    [TestMethod]
    public void Modules_WithoutTranslations_GenerateNothing()
    {
        var modules = ModuleFactory.Create(
            new GeneratorConfig { I18n = new I18nConfig { Source = "i18n", References = ["**"], CSharp = new() { Output = "cs", Namespace = "N" }, TypeScript = new() { Output = "ts" } } },
            "/work");

        Assert.IsEmpty(modules.SelectMany(module => module.Generate(new GenerationModel(null))));
    }

    [TestMethod]
    public void ModuleFactory_NormalizesOutputDirectories()
    {
        var modules = ModuleFactory.Create(
            new GeneratorConfig { I18n = new I18nConfig { Source = "i18n", References = ["**"], CSharp = new() { Output = "./cs/", Namespace = "N" }, TypeScript = new() { Output = "." } } },
            "/work");

        CollectionAssert.AreEqual(new[] { "cs", "." }, modules.Select(module => module.OutputDirectory).ToArray());
        CollectionAssert.AreEqual(
            new[] { "cs/TextKeys.g.cs", "cs/TextCatalog.g.cs", "texts.ts" },
            modules.SelectMany(module => module.Generate(Empty)).Select(file => file.Path).ToArray());
    }

    [TestMethod]
    public void ModuleFactory_WithoutOutputs_CreatesNoModules()
    {
        Assert.IsEmpty(ModuleFactory.Create(new GeneratorConfig { I18n = new I18nConfig { Source = "i18n", References = ["**"] } }, "/work"));
        Assert.IsEmpty(ModuleFactory.Create(new GeneratorConfig(), "/work"));
    }

    [TestMethod]
    public void CSharp_EmptyModel_CompilesToEmptyClasses()
    {
        var module = new CSharpI18nModule(new CSharpOutputConfig { Output = "cs", Namespace = "N", KeysClass = "K", CatalogClass = "C" });

        var files = module.Generate(Empty).ToArray();

        Assert.AreEqual(
            GeneratedHeader.Text +
            "namespace N\n{\n    /// <summary>Translation keys generated from the i18n resource files.</summary>\n" +
            "    [global::System.CodeDom.Compiler.GeneratedCode(\"D365Tools.Generators\", \"1.0.0\")]\n" +
            "    public static class K\n    {\n    }\n}\n",
            files[0].Content);
        StringAssert.Contains(files[1].Content, "return new global::D365Tools.Runtime.I18n.TranslationEntry[]\n            {\n            };\n", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Docs_MultiLineTexts_StayOnOneLine()
    {
        var key = new TextKey("a.b", ["a", "b"], [new LocalizedText("en", "x\r\ny <z> &")], []);
        var model = new GenerationModel(new I18nModel(["en"], [key]));

        var csharp = new CSharpI18nModule(new CSharpOutputConfig { Output = "cs", Namespace = "N" }).Generate(model).First().Content;
        var typeScript = new TypeScriptI18nModule(new TypeScriptOutputConfig { Output = "ts" }).Generate(model).Single().Content;

        StringAssert.Contains(csharp, "/// <summary>x y &lt;z&gt; &amp;</summary>\n", System.StringComparison.Ordinal);
        StringAssert.Contains(typeScript, "/** x y <z> & */\n", System.StringComparison.Ordinal);
    }
}
