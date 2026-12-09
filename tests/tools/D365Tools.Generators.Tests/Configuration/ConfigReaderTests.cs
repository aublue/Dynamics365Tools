// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Configuration;

[TestClass]
public sealed class ConfigReaderTests
{
    private const string ValidI18n =
        "\"source\": \"i18n\", \"references\": [\"src/**\"], " +
        "\"csharp\": { \"output\": \"out/cs\", \"namespace\": \"Acme.Texts\" }, \"typescript\": { \"output\": \"out/ts\" }";

    private static (GeneratorConfig? Config, List<Diagnostic> Diagnostics) Read(string json)
    {
        var fileSystem = new InMemoryFileSystem().With(GeneratorConfig.FileName, json);
        var diagnostics = new List<Diagnostic>();
        var config = new ConfigReader(fileSystem).Read(InMemoryFileSystem.PathOf(GeneratorConfig.FileName), diagnostics);
        return (config, diagnostics);
    }

    private static string[] Problems(string i18nProperties)
    {
        var (config, diagnostics) = Read("{ \"i18n\": { " + i18nProperties + " } }");
        Assert.AreEqual(diagnostics.Count > 0, config is null, "A configuration with problems must not be returned.");
        return diagnostics.Select(d => d.ToString()).ToArray();
    }

    [TestMethod]
    public void Read_FullConfig_AppliesDefaults()
    {
        var (config, diagnostics) = Read("{ \"$schema\": \"x.json\", \"i18n\": { " + ValidI18n + " } }");

        Assert.IsEmpty(diagnostics);
        Assert.IsNotNull(config?.I18n);
        Assert.AreEqual("x.json", config.Schema);
        CollectionAssert.AreEqual(new[] { "en", "de" }, config.I18n.Languages.ToArray());
        Assert.AreEqual("en", config.I18n.DefaultLanguage);
        Assert.AreEqual("TextKeys", config.I18n.CSharp?.KeysClass);
        Assert.AreEqual("TextCatalog", config.I18n.CSharp?.CatalogClass);
        Assert.AreEqual("texts.ts", config.I18n.TypeScript?.FileName);
    }

    [TestMethod]
    public void Read_EmptyObject_HasNoSections()
    {
        var (config, diagnostics) = Read("{}");

        Assert.IsEmpty(diagnostics);
        Assert.IsNull(config?.I18n);
    }

    [TestMethod]
    public void Read_MissingFile_ReportsNotFound()
    {
        var diagnostics = new List<Diagnostic>();

        var config = new ConfigReader(new InMemoryFileSystem()).Read("/work/none.json", diagnostics);

        Assert.IsNull(config);
        Assert.AreEqual(
            "error generator.config.notFound: The configuration file /work/none.json does not exist.",
            diagnostics.Single().ToString());
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{ \"unknown\": 1 }")]
    [DataRow("{ \"i18n\": { \"references\": [] } }")]
    [DataRow("{ \"i18n\": { \"source\": null, \"references\": [] } }")]
    [DataRow("{ ")]
    public void Read_InvalidJson_ReportsConfigInvalid(string json)
    {
        var (config, diagnostics) = Read(json);

        Assert.IsNull(config);
        Assert.AreEqual(DiagnosticCodes.ConfigInvalid, diagnostics.Single().Code);
        Assert.AreEqual(GeneratorConfig.FileName, diagnostics.Single().File);
    }

    [TestMethod]
    public void Read_NullDocument_ExplainsThatAnObjectIsNeeded()
    {
        Assert.AreEqual("The configuration must be a JSON object.", Read("null").Diagnostics.Single().Message);
    }

    [TestMethod]
    public void Validate_InvalidValues_AreAllReported()
    {
        var problems = Problems(
            "\"source\": \"../i18n\", \"references\": [], \"languages\": [\"en\", \"DE\", \"en\", \"de-at\"], \"defaultLanguage\": \"fr\", " +
            "\"csharp\": { \"output\": \"/abs\", \"namespace\": \"Acme..Texts\", \"keysClass\": \"1Keys\", \"catalogClass\": \"Cat-alog\" }, " +
            "\"typescript\": { \"output\": \"../out\", \"fileName\": \"sub/texts.ts\" }");

        CollectionAssert.AreEqual(
            new[]
            {
                "d365tools.config.json: error generator.config.invalid: i18n.languages: \"DE\" is not a lower-case language tag such as \"en\" or \"de-at\".",
                "d365tools.config.json: error generator.config.invalid: i18n.languages: \"en\" is listed more than once.",
                "d365tools.config.json: error generator.config.invalid: i18n.defaultLanguage \"fr\" must be one of i18n.languages.",
                "d365tools.config.json: error generator.config.invalid: i18n.source \"../i18n\" must stay inside the directory of the configuration file.",
                "d365tools.config.json: error generator.config.invalid: i18n.references needs at least one glob of files that use the generated keys.",
                "d365tools.config.json: error generator.config.invalid: i18n.csharp.output \"/abs\" must stay inside the directory of the configuration file.",
                "d365tools.config.json: error generator.config.invalid: i18n.csharp.namespace \"Acme..Texts\" is not a valid C# namespace.",
                "d365tools.config.json: error generator.config.invalid: i18n.csharp.keysClass \"1Keys\" is not a valid C# identifier.",
                "d365tools.config.json: error generator.config.invalid: i18n.csharp.catalogClass \"Cat-alog\" is not a valid C# identifier.",
                "d365tools.config.json: error generator.config.invalid: i18n.typescript.output \"../out\" must stay inside the directory of the configuration file.",
                "d365tools.config.json: error generator.config.invalid: i18n.typescript.fileName \"sub/texts.ts\" must be a plain file name ending in \".ts\".",
            },
            problems);
    }

    [TestMethod]
    [DataRow("\"languages\": [\"en\", \"en-gb\", \"de-at\", \"gsw\"]")]
    [DataRow("\"languages\": [\"de\"], \"defaultLanguage\": \"de\"")]
    public void Validate_ValidLanguages_AreAccepted(string languages)
    {
        Assert.IsEmpty(Problems("\"source\": \"i18n\", \"references\": [\"**\"], " + languages));
    }

    [TestMethod]
    [DataRow("\"namespace\": \"_Acme.Texts2\", \"keysClass\": \"K\", \"catalogClass\": \"_c\"")]
    [DataRow("\"namespace\": \"Acme\"")]
    public void Validate_ValidCSharpNames_AreAccepted(string names)
    {
        Assert.IsEmpty(Problems("\"source\": \"i18n\", \"references\": [\"**\"], \"csharp\": { \"output\": \"o\", " + names + " }"));
    }

    [TestMethod]
    [DataRow("\"Acme.\"")]
    [DataRow("\"Ac me\"")]
    [DataRow("\"Acme.Text$\"")]
    [DataRow("\"Acme\\n\"")]
    public void Validate_InvalidNamespace_IsReported(string name)
    {
        Assert.HasCount(1, Problems("\"source\": \"i18n\", \"references\": [\"**\"], \"csharp\": { \"output\": \"o\", \"namespace\": " + name + " }"));
    }

    [TestMethod]
    [DataRow("\"texts.ts\"", 0)]
    [DataRow("\"i18n-texts.v1.ts\"", 0)]
    [DataRow("\"texts.tsx\"", 1)]
    [DataRow("\"texts.ts.bak\"", 1)]
    [DataRow("\".ts\"", 1)]
    [DataRow("\"a b.ts\"", 1)]
    [DataRow("\"texts.ts\\n\"", 1)]
    public void Validate_TypeScriptFileName(string fileName, int problems)
    {
        Assert.HasCount(problems, Problems("\"source\": \"i18n\", \"references\": [\"**\"], \"typescript\": { \"output\": \"o\", \"fileName\": " + fileName + " }"));
    }

    [TestMethod]
    [DataRow("\"de-\"")]
    [DataRow("\"d\"")]
    [DataRow("\"deutsch\"")]
    [DataRow("\"de_at\"")]
    [DataRow("\"en \"")]
    [DataRow("\"de\\n\"")]
    public void Validate_InvalidLanguageTag_IsReported(string language)
    {
        Assert.HasCount(1, Problems("\"source\": \"i18n\", \"references\": [\"**\"], \"languages\": [\"en\", " + language + "]"));
    }
}
