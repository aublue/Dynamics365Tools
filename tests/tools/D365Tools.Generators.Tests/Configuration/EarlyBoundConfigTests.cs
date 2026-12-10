// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.Hosting;
using D365Tools.Generators.Modules.EarlyBound;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Configuration;

[TestClass]
public sealed class EarlyBoundConfigTests
{
    private const string ValidCSharp = "\"csharp\": { \"output\": \"out/model\", \"namespace\": \"Acme.Model\" }";

    private static (GeneratorConfig? Config, string[] Problems) Read(string earlyBound)
    {
        var fileSystem = new InMemoryFileSystem().With(GeneratorConfig.FileName, "{ \"earlyBound\": { " + earlyBound + " } }");
        var diagnostics = new List<Diagnostic>();
        var config = new ConfigReader(fileSystem).Read(InMemoryFileSystem.PathOf(GeneratorConfig.FileName), diagnostics);
        Assert.AreEqual(diagnostics.Count > 0, config is null, "A configuration with problems must not be returned.");
        return (config, diagnostics.Select(diagnostic => diagnostic.ToString()).ToArray());
    }

    private static void AssertProblem(string earlyBound, string expected)
    {
        CollectionAssert.AreEqual(
            new[] { "d365tools.config.json: error generator.config.invalid: " + expected },
            Read(earlyBound).Problems);
    }

    [TestMethod]
    public void Read_MinimalSection_AppliesDefaults()
    {
        var (config, problems) = Read("\"snapshot\": \"metadata\", \"tables\": [\"account\"], " + ValidCSharp);

        Assert.IsEmpty(problems);
        var earlyBound = config!.EarlyBound!;
        Assert.AreEqual("metadata", earlyBound.Snapshot);
        CollectionAssert.AreEqual(new[] { "account" }, earlyBound.Tables.ToArray());
        Assert.IsEmpty(earlyBound.CustomApis);
        Assert.AreEqual(1033, earlyBound.LabelLanguage);
        Assert.AreEqual("out/model", earlyBound.CSharp!.Output);
        Assert.AreEqual("Acme.Model", earlyBound.CSharp.Namespace);
        Assert.AreEqual("EarlyBound.projitems", earlyBound.CSharp.ProjectFile);
        Assert.IsTrue(earlyBound.CSharp.ProxyTypesAssembly);
    }

    [TestMethod]
    public void Read_AllSettings_AreTaken()
    {
        var (config, problems) = Read(
            "\"snapshot\": \".\", \"tables\": [\"account\", \"acme_project\"], \"customApis\": [\"acme_Do\", \"Other\"], \"labelLanguage\": 1031, " +
            "\"csharp\": { \"output\": \".\", \"namespace\": \"Model\", \"projectFile\": \"My-Model_1.projitems\", \"proxyTypesAssembly\": false }");

        Assert.IsEmpty(problems);
        var earlyBound = config!.EarlyBound!;
        CollectionAssert.AreEqual(new[] { "acme_Do", "Other" }, earlyBound.CustomApis.ToArray());
        Assert.AreEqual(1031, earlyBound.LabelLanguage);
        Assert.AreEqual("My-Model_1.projitems", earlyBound.CSharp!.ProjectFile);
        Assert.IsFalse(earlyBound.CSharp.ProxyTypesAssembly);
    }

    [TestMethod]
    public void Read_WithoutOutput_IsValidAndCreatesNoModule()
    {
        var (config, problems) = Read("\"snapshot\": \"metadata\", \"tables\": [\"account\"]");

        Assert.IsEmpty(problems);
        Assert.IsNull(config!.EarlyBound!.CSharp);
        Assert.IsEmpty(ModuleFactory.Create(config, InMemoryFileSystem.Root));
    }

    [TestMethod]
    public void ModuleFactory_EarlyBoundOutput_CreatesModuleWithNormalizedDirectory()
    {
        var (config, _) = Read("\"snapshot\": \"metadata\", \"tables\": [\"account\"], \"csharp\": { \"output\": \"./out/../out/model/\", \"namespace\": \"Acme.Model\" }");

        var modules = ModuleFactory.Create(config!, InMemoryFileSystem.Root);

        Assert.HasCount(1, modules);
        Assert.IsInstanceOfType<CSharpEarlyBoundModule>(modules[0]);
        Assert.AreEqual("out/model", modules[0].OutputDirectory);
    }

    [TestMethod]
    public void ModuleFactory_TypeScriptOutput_CreatesModuleWithNormalizedDirectoryAfterTheCSharpOne()
    {
        var (config, problems) = Read(
            "\"snapshot\": \"metadata\", \"tables\": [\"account\"], \"labelLanguage\": 1031, " + ValidCSharp + ", \"typescript\": { \"output\": \"./web/../web/model/\" }");

        var modules = ModuleFactory.Create(config!, InMemoryFileSystem.Root);

        Assert.IsEmpty(problems);
        Assert.AreEqual("./web/../web/model/", config!.EarlyBound!.TypeScript!.Output);
        Assert.HasCount(2, modules);
        Assert.IsInstanceOfType<CSharpEarlyBoundModule>(modules[0]);
        Assert.IsInstanceOfType<TypeScriptEarlyBoundModule>(modules[1]);
        Assert.AreEqual("web/model", modules[1].OutputDirectory);
        var files = modules[1].Generate(new D365Tools.Generators.Output.GenerationModel(null)
        {
            Metadata = Snapshots.Of(Snapshots.Table("thing") with { DisplayName = Snapshots.Labels((1031, "Ding"), (1033, "Thing")) }),
        });
        StringAssert.Contains(files.Single(file => file.Path == "web/model/tables/Thing.ts").Content, "/** Ding (table thing). */", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_TypeScriptOutputOutsideTheConfigurationDirectory_IsRejected()
    {
        AssertProblem(
            "\"snapshot\": \"metadata\", \"tables\": [\"account\"], \"typescript\": { \"output\": \"../web\" }",
            "earlyBound.typescript.output \"../web\" must stay inside the directory of the configuration file.");
    }

    [TestMethod]
    public void Read_SnapshotOutsideTheConfigurationDirectory_IsRejected()
    {
        AssertProblem(
            "\"snapshot\": \"../metadata\", \"tables\": [\"account\"], " + ValidCSharp,
            "earlyBound.snapshot \"../metadata\" must stay inside the directory of the configuration file.");
    }

    [TestMethod]
    public void Read_NoTables_IsRejected()
    {
        AssertProblem(
            "\"snapshot\": \"metadata\", \"tables\": [], " + ValidCSharp,
            "earlyBound.tables needs at least one table; there is no \"generate everything\" default.");
    }

    [TestMethod]
    public void Read_InvalidOrRepeatedTables_AreRejected()
    {
        var (_, problems) = Read("\"snapshot\": \"metadata\", \"tables\": [\"Account\", \"contact\", \"contact\", \"*\"], " + ValidCSharp);

        CollectionAssert.AreEqual(
            new[]
            {
                "d365tools.config.json: error generator.config.invalid: earlyBound.tables: \"Account\" is not a logical table name such as \"account\".",
                "d365tools.config.json: error generator.config.invalid: earlyBound.tables: \"*\" is not a logical table name such as \"account\".",
                "d365tools.config.json: error generator.config.invalid: earlyBound.tables: \"contact\" is listed more than once.",
            },
            problems);
    }

    [TestMethod]
    public void Read_InvalidOrRepeatedCustomApis_AreRejected()
    {
        var (_, problems) = Read("\"snapshot\": \"metadata\", \"tables\": [\"account\"], \"customApis\": [\"acme Do\", \"acme_Do\", \"acme_Do\"], " + ValidCSharp);

        CollectionAssert.AreEqual(
            new[]
            {
                "d365tools.config.json: error generator.config.invalid: earlyBound.customApis: \"acme Do\" is not a unique name such as \"acme_DoWork\".",
                "d365tools.config.json: error generator.config.invalid: earlyBound.customApis: \"acme_Do\" is listed more than once.",
            },
            problems);
    }

    [TestMethod]
    public void Read_InvalidOutputSettings_AreRejected()
    {
        var (_, problems) = Read(
            "\"snapshot\": \"metadata\", \"tables\": [\"account\"], " +
            "\"csharp\": { \"output\": \"../out\", \"namespace\": \"Acme..Model\", \"projectFile\": \"sub/Model.projitems\" }");

        CollectionAssert.AreEqual(
            new[]
            {
                "d365tools.config.json: error generator.config.invalid: earlyBound.csharp.output \"../out\" must stay inside the directory of the configuration file.",
                "d365tools.config.json: error generator.config.invalid: earlyBound.csharp.namespace \"Acme..Model\" is not a valid C# namespace.",
                "d365tools.config.json: error generator.config.invalid: earlyBound.csharp.projectFile \"sub/Model.projitems\" must be a plain file name ending in \".projitems\".",
            },
            problems);
    }

    [TestMethod]
    [DataRow("Model.projitems.txt")]
    [DataRow("Model.csproj")]
    [DataRow(".projitems")]
    [DataRow("Model projitems")]
    [DataRow("Model.projitems\n")]
    [DataRow("a b.projitems")]
    [DataRow("Modelxprojitems")]
    public void Read_ProjectFileThatIsNoPlainProjitemsName_IsRejected(string name)
    {
        var (config, _) = Read("\"snapshot\": \"metadata\", \"tables\": [\"account\"], \"csharp\": { \"output\": \"out\", \"namespace\": \"Acme\", \"projectFile\": " + System.Text.Json.JsonSerializer.Serialize(name) + " }");

        Assert.IsNull(config);
    }
}
