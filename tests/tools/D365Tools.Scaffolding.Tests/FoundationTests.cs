// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

[TestClass]
public sealed class NameRulesTests
{
    [TestMethod]
    [DataRow("A")]
    [DataRow("AccountAudit")]
    [DataRow("Account2")]
    public void PascalCase_Valid_IsReturned(string name) => Assert.AreEqual(name, NameRules.PascalCase(name));

    [TestMethod]
    [DataRow("")]
    [DataRow("account")]
    [DataRow("1Account")]
    [DataRow("Account_Audit")]
    [DataRow("Account Audit")]
    [DataRow("AccountÄ")]
    [DataRow("Account\n")]
    public void PascalCase_Invalid_Fails(string name)
    {
        Assert.AreEqual(("scaffold.name.notPascalCase", "name=" + name), Assertions.Fails(() => NameRules.PascalCase(name)));
    }

    [TestMethod]
    [DataRow("account")]
    [DataRow("acme_order2")]
    public void LogicalName_Valid_IsReturned(string name) => Assert.AreEqual(name, NameRules.LogicalName(name));

    [TestMethod]
    [DataRow("")]
    [DataRow("Account")]
    [DataRow("_account")]
    [DataRow("1account")]
    [DataRow("acc-ount")]
    [DataRow("account\n")]
    public void LogicalName_Invalid_Fails(string name)
    {
        Assert.AreEqual(("scaffold.name.notLogicalName", "name=" + name), Assertions.Fails(() => NameRules.LogicalName(name)));
    }

    [TestMethod]
    [DataRow("acme_CalculateScore")]
    [DataRow("ab_x")]
    [DataRow("abcdefgh_Api1")]
    [DataRow("a1_calc")]
    public void CustomApi_WithPrefix_IsReturned(string name) => Assert.AreEqual(name, NameRules.CustomApi(name));

    [TestMethod]
    [DataRow("CalculateScore")]
    [DataRow("calculateScore")]
    [DataRow("a_Calc")]
    [DataRow("abcdefghi_Calc")]
    [DataRow("Acme_Calc")]
    [DataRow("acme_")]
    [DataRow("acme_1Calc")]
    [DataRow("acme_Calc_Score")]
    [DataRow("1cme_Calc")]
    [DataRow("acme_Calc\n")]
    public void CustomApi_Invalid_Fails(string name)
    {
        Assert.AreEqual(("scaffold.name.notCustomApi", "name=" + name), Assertions.Fails(() => NameRules.CustomApi(name)));
    }

    [TestMethod]
    public void Conversions_ProduceTheExpectedNames()
    {
        Assert.AreEqual("CalculateScore", NameRules.CustomApiBaseName("acme_CalculateScore"));
        Assert.AreEqual("Calc", NameRules.CustomApiBaseName("acme_calc"));
        Assert.AreEqual("Acme_calc", NameRules.UpperFirst("acme_calc"));
        Assert.AreEqual("character-counter", NameRules.Kebab("CharacterCounter"));
        Assert.AreEqual("foo", NameRules.Kebab("Foo"));
        Assert.AreEqual("characterCounter", NameRules.Camel("CharacterCounter"));
    }
}

[TestClass]
public sealed class ProjectFilesTests
{
    private static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dvt-scaffold-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [TestMethod]
    public void DiskFiles_WriteCreatesFoldersAndUsesUtf8WithoutBom()
    {
        var root = NewDirectory();
        try
        {
            var files = new DiskProjectFiles(root);

            Assert.IsFalse(files.Exists("a/b/c.txt"));
            files.WriteAllText("a/b/c.txt", "Grüße");

            Assert.IsTrue(files.Exists("a/b/c.txt"));
            Assert.AreEqual("Grüße", files.ReadAllText("a/b/c.txt"));
            CollectionAssert.AreEqual(new byte[] { 0x47, 0x72, 0xC3, 0xBC }, File.ReadAllBytes(Path.Combine(root, "a", "b", "c.txt")).Take(4).ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Find_SearchesUpwardsFromTheCurrentDirectory()
    {
        var root = NewDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, ProjectRoot.ConfigFileName), "{}");
            var nested = Path.Combine(root, "a", "b");
            Directory.CreateDirectory(nested);

            Assert.AreEqual(root, ProjectRoot.Find(nested, null));
            Assert.AreEqual(root, ProjectRoot.Find(root, null));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Find_WithExplicitRoot_DoesNotSearchUpwards()
    {
        var root = NewDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, ProjectRoot.ConfigFileName), "{}");
            var nested = Path.Combine(root, "a");
            Directory.CreateDirectory(nested);

            Assert.AreEqual(root, ProjectRoot.Find("/unused", root));
            var (code, arguments) = Assertions.Fails(() => ProjectRoot.Find(root, nested));
            Assert.AreEqual("scaffold.root.notFound", code);
            Assert.AreEqual("path=" + nested, arguments);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Find_WithoutConfiguration_Fails()
    {
        var root = NewDirectory();
        try
        {
            Assert.AreEqual("scaffold.root.notFound", Assertions.Code(() => ProjectRoot.Find(root, null)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

[TestClass]
public sealed class ScaffoldPlanTests
{
    [TestMethod]
    public void Plan_RecordsOperationsAndWritesThemOnApply()
    {
        var files = new MemoryFiles();
        files.Files["old.txt"] = "old";
        var plan = new ScaffoldPlan(files);

        plan.Create("new.txt", "new");
        plan.Edit("old.txt", "changed");

        CollectionAssert.AreEqual(
            new[] { new FileOperation(FileAction.Create, "new.txt", "new"), new FileOperation(FileAction.Edit, "old.txt", "changed") },
            plan.Operations.ToArray());
        Assert.IsFalse(files.Exists("new.txt"));
        Assert.AreEqual("old", files.ReadAllText("old.txt"));

        plan.Apply();

        Assert.AreEqual("new", files.ReadAllText("new.txt"));
        Assert.AreEqual("changed", files.ReadAllText("old.txt"));
    }

    [TestMethod]
    public void Create_ExistingFile_FailsWithoutOverwriting()
    {
        var files = new MemoryFiles();
        files.Files["a.txt"] = "keep";
        var plan = new ScaffoldPlan(files);

        Assert.AreEqual(("scaffold.file.exists", "path=a.txt"), Assertions.Fails(() => plan.Create("a.txt", "x")));
        Assert.AreEqual(0, plan.Operations.Count);
        Assert.AreEqual("keep", files.ReadAllText("a.txt"));
    }
}

[TestClass]
public sealed class ProjectConfigTests
{
    [TestMethod]
    public void Parse_TemplateConfiguration()
    {
        var config = ProjectConfig.Parse(Repository.Template().ReadAllText("d365tools.config.json"));

        Assert.AreEqual("i18n", config.I18n!.Source);
        CollectionAssert.AreEqual(new[] { "en", "de" }, config.I18n.Languages.ToArray());
        Assert.AreEqual("en", config.I18n.DefaultLanguage);
        Assert.AreEqual("TextKeys", config.I18n.KeysClass);
        Assert.AreEqual("metadata", config.EarlyBound!.Snapshot);
        CollectionAssert.AreEqual(new[] { "account" }, config.EarlyBound.Tables.ToArray());
        CollectionAssert.AreEqual(new[] { "acme_CalculateScore" }, config.EarlyBound.CustomApis.ToArray());
        Assert.AreEqual("Acme.Model", config.EarlyBound.Namespace);
    }

    [TestMethod]
    public void Parse_Defaults()
    {
        var config = ProjectConfig.Parse("""{"i18n":{"languages":["de","en"]},"earlyBound":{"csharp":{"namespace":"X"}}}""");

        Assert.AreEqual("i18n", config.I18n!.Source);
        Assert.AreEqual("de", config.I18n.DefaultLanguage);
        Assert.IsNull(config.I18n.KeysClass);
        Assert.AreEqual("metadata", config.EarlyBound!.Snapshot);
        Assert.AreEqual(0, config.EarlyBound.Tables.Count);
        Assert.AreEqual(0, config.EarlyBound.CustomApis.Count);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("[]")]
    [DataRow("""{"i18n":[],"earlyBound":5}""")]
    [DataRow("""{"i18n":{"languages":[]},"earlyBound":{}}""")]
    [DataRow("""{"i18n":{"languages":"en"},"earlyBound":{"csharp":{}}}""")]
    [DataRow("""{"i18n":{"languages":[1]},"earlyBound":{"csharp":{"namespace":3}}}""")]
    public void Parse_MissingOrMalformedSections_AreNull(string json)
    {
        var config = ProjectConfig.Parse(json);

        Assert.IsNull(config.I18n);
        Assert.IsNull(config.EarlyBound);
    }

    [TestMethod]
    public void Parse_ExplicitValues_ReplaceTheDefaults()
    {
        var config = ProjectConfig.Parse("""{"i18n":{"source":"texts","languages":["de","en"],"defaultLanguage":"en"},"earlyBound":{"snapshot":"snap","csharp":{"namespace":"X"}}}""");

        Assert.AreEqual("texts", config.I18n!.Source);
        Assert.AreEqual("en", config.I18n.DefaultLanguage);
        Assert.AreEqual("snap", config.EarlyBound!.Snapshot);
    }

    [TestMethod]
    public void Parse_IgnoresNonTextEntries()
    {
        var config = ProjectConfig.Parse("""{"i18n":{"source":4,"languages":["en",2],"defaultLanguage":null,"csharp":{"keysClass":1}},"earlyBound":{"snapshot":1,"tables":["a",7],"csharp":{"namespace":"N"}}}""");

        Assert.AreEqual("i18n", config.I18n!.Source);
        CollectionAssert.AreEqual(new[] { "en" }, config.I18n.Languages.ToArray());
        Assert.AreEqual("en", config.I18n.DefaultLanguage);
        Assert.IsNull(config.I18n.KeysClass);
        Assert.AreEqual("metadata", config.EarlyBound!.Snapshot);
        CollectionAssert.AreEqual(new[] { "a" }, config.EarlyBound.Tables.ToArray());
    }

    [TestMethod]
    public void Open_InvalidJson_FailsWithAKeyedError()
    {
        var files = new MemoryFiles();
        files.Files[ProjectRoot.ConfigFileName] = "{";

        Assert.AreEqual(("scaffold.config.invalid", "path=d365tools.config.json"), Assertions.Fails(() => ProjectContext.Open(files)));
    }

    [TestMethod]
    public void Require_MissingSections_Fail()
    {
        var context = new ProjectContext(new MemoryFiles(), new ProjectConfig(null, null));

        Assert.AreEqual(("scaffold.config.sectionMissing", "section=i18n"), Assertions.Fails(() => context.RequireI18n()));
        Assert.AreEqual(("scaffold.config.sectionMissing", "section=earlyBound"), Assertions.Fails(() => context.RequireEarlyBound()));
    }

    [TestMethod]
    public void Namespaces_ComeFromTheProjectFiles()
    {
        var project = Repository.Project(Repository.Template());

        Assert.AreEqual("Acme.Plugins", project.PluginsNamespace());
        Assert.AreEqual("Acme.Plugins.Tests", project.PluginTestsNamespace());
    }

    [TestMethod]
    public void Namespaces_WithoutRootNamespace_Fail()
    {
        var files = Repository.Template();
        files.Files["backend/Plugins/Plugins.csproj"] = "<Project />";
        var project = Repository.Project(files);

        Assert.AreEqual(
            ("scaffold.config.sectionMissing", "section=backend/Plugins/Plugins.csproj RootNamespace"),
            Assertions.Fails(() => project.PluginsNamespace()));
    }

    [TestMethod]
    public void Templates_UnknownTemplate_Fails()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => Templates.Render("missing.tpl", new Dictionary<string, string>()));
    }
}
