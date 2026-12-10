// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

[TestClass]
public sealed class FormScriptScaffolderTests
{
    private const string Entry = "frontend/forms/account/AccountMainForm.entry.ts";

    private static ScaffoldPlan Plan(MemoryFiles files, string table = "account", string form = "AccountMainForm", string name = "Foo") =>
        FormScriptScaffolder.Plan(new FormScriptRequest(table, form, name), Repository.Project(files));

    [TestMethod]
    public void Plan_RegistersTheScriptInTheExistingEntry()
    {
        var files = Repository.Template();

        var plan = Plan(files);

        CollectionAssert.AreEqual(
            new[] { "frontend/forms/account/Foo.script.ts", "frontend/test/foo.test.ts", Entry },
            plan.Operations.Select(operation => operation.Path).ToArray());
        CollectionAssert.AreEqual(
            new[] { FileAction.Create, FileAction.Create, FileAction.Edit },
            plan.Operations.Select(operation => operation.Action).ToArray());
        Golden.Assert("form-script", plan.Operations[0].Content);
        Golden.Assert("form-script-test", plan.Operations[1].Content);
        Golden.Assert("form-entry-edited", plan.Operations[2].Content);
    }

    [TestMethod]
    public void Plan_NewEntry_IsCreatedWithTheScriptRegistered()
    {
        var files = Repository.Template();
        files.Files["frontend/generated/earlybound/forms/AccountQuickForm.ts"] = "x";

        var plan = Plan(files, form: "AccountQuickForm", name: "Bar");

        Assert.AreEqual(FileAction.Create, plan.Operations[2].Action);
        Assert.AreEqual("frontend/forms/account/AccountQuickForm.entry.ts", plan.Operations[2].Path);
        Golden.Assert("form-entry-new", plan.Operations[2].Content);
    }

    [TestMethod]
    public void Plan_SecondScript_IsAppendedAfterTheFirst()
    {
        var files = Repository.Template();
        var first = Plan(files);
        first.Apply();

        var second = Plan(files, name: "Baz");

        var entry = second.Operations[2].Content;
        Assert.IsTrue(entry.IndexOf("    FooScript,\n    BazScript,\n    // dvt:scripts\n", StringComparison.Ordinal) > 0, entry);
        Assert.IsTrue(entry.IndexOf("import { FooScript } from \"./Foo.script.ts\";\nimport { BazScript } from \"./Baz.script.ts\";\n// dvt:imports", StringComparison.Ordinal) > 0, entry);
    }

    [TestMethod]
    public void Plan_ScriptRegisteredAlready_Fails()
    {
        var files = Repository.Template();
        files.Files.Remove("frontend/forms/account/CreditLimit.script.ts");

        Assert.AreEqual(
            ("scaffold.form.scriptRegistered", "script=CreditLimitScript; path=" + Entry),
            Assertions.Fails(() => Plan(files, name: "CreditLimit")));
    }

    [TestMethod]
    public void Plan_NameOnlyMentionedOrPrefixOfAnotherImport_IsNotRegistered()
    {
        var files = Repository.Template();
        files.Files[Entry] = files.Files[Entry].Replace("// dvt:imports", "// FooScript } is planned\nimport { FooScriptExtra } from \"./x.ts\";\n// dvt:imports", StringComparison.Ordinal);

        var plan = Plan(files);

        Assert.AreEqual(3, plan.Operations.Count);
    }

    [TestMethod]
    public void Plan_MarkerOnTheFirstLine_IsFound()
    {
        var files = Repository.Template();
        files.Files[Entry] = "// dvt:imports\n  // dvt:scripts\n";

        Assert.AreEqual("import { FooScript } from \"./Foo.script.ts\";\n// dvt:imports\n  FooScript,\n  // dvt:scripts\n", Plan(files).Operations[2].Content);
    }

    [TestMethod]
    public void Plan_ExistingScriptFile_IsNeverOverwritten()
    {
        var files = Repository.Template();
        files.Files["frontend/forms/account/Other.script.ts"] = "x";

        Assert.AreEqual(
            ("scaffold.file.exists", "path=frontend/forms/account/Other.script.ts"),
            Assertions.Fails(() => Plan(files, name: "Other")));
    }

    [TestMethod]
    public void Plan_ExistingTestFile_IsNeverOverwritten()
    {
        var files = Repository.Template();
        files.Files["frontend/test/foo.test.ts"] = "x";

        Assert.AreEqual("scaffold.file.exists", Assertions.Code(() => Plan(files)));
    }

    [TestMethod]
    public void Plan_MarkerMissing_FailsWithoutChangingAnything()
    {
        var withoutImports = Repository.Template();
        withoutImports.Files[Entry] = withoutImports.Files[Entry].Replace("// dvt:imports\n", string.Empty, StringComparison.Ordinal);
        var withoutScripts = Repository.Template();
        withoutScripts.Files[Entry] = withoutScripts.Files[Entry].Replace("    // dvt:scripts\n", string.Empty, StringComparison.Ordinal);

        Assert.AreEqual(("scaffold.form.entryMarkerMissing", "path=" + Entry + "; marker=// dvt:imports"), Assertions.Fails(() => Plan(withoutImports)));
        Assert.AreEqual(("scaffold.form.entryMarkerMissing", "path=" + Entry + "; marker=// dvt:scripts"), Assertions.Fails(() => Plan(withoutScripts)));
    }

    [TestMethod]
    public void Plan_MarkerInsideAStringOrMidLine_IsNotAMarker()
    {
        var files = Repository.Template();
        files.Files[Entry] = files.Files[Entry].Replace("// dvt:scripts", "x // dvt:scripts", StringComparison.Ordinal);

        Assert.AreEqual("scaffold.form.entryMarkerMissing", Assertions.Code(() => Plan(files)));
    }

    [TestMethod]
    public void Plan_FormTypeNotGenerated_Fails()
    {
        var files = Repository.Template();

        Assert.AreEqual(
            ("scaffold.form.notGenerated", "form=MissingForm; path=frontend/generated/earlybound/forms/MissingForm.ts"),
            Assertions.Fails(() => Plan(files, form: "MissingForm")));
    }

    [TestMethod]
    public void Plan_InvalidNames_Fail()
    {
        var files = Repository.Template();

        Assert.AreEqual("scaffold.name.notLogicalName", Assertions.Code(() => Plan(files, table: "Account")));
        Assert.AreEqual(("scaffold.name.notPascalCase", "name=accountMainForm"), Assertions.Fails(() => Plan(files, form: "accountMainForm")));
        Assert.AreEqual(("scaffold.name.notPascalCase", "name=foo"), Assertions.Fails(() => Plan(files, name: "foo")));
    }
}

[TestClass]
public sealed class I18nKeyScaffolderTests
{
    private static ScaffoldPlan Plan(MemoryFiles files, string key, string? en, string? de, params (string Language, string Text)[] more)
    {
        var texts = new Dictionary<string, string>();
        if (en is not null)
        {
            texts["en"] = en;
        }

        if (de is not null)
        {
            texts["de"] = de;
        }

        foreach (var (language, text) in more)
        {
            texts[language] = text;
        }

        return I18nKeyScaffolder.Plan(new I18nKeyRequest(key, texts), Repository.Project(files));
    }

    [TestMethod]
    public void Plan_InsertsIntoEveryLanguageFileInSortedPosition()
    {
        var plan = Plan(Repository.Template(), "account.number.hint", "Hint {name}", "Hinweis {name}");

        CollectionAssert.AreEqual(new[] { "i18n/en.json", "i18n/de.json" }, plan.Operations.Select(operation => operation.Path).ToArray());
        Assert.IsTrue(plan.Operations.All(operation => operation.Action == FileAction.Edit));
        Golden.Assert("i18n-en", plan.Operations[0].Content);
        Golden.Assert("i18n-de", plan.Operations[1].Content);
    }

    [TestMethod]
    public void Plan_NewGroupsAndKeys_AreInsertedBeforeTheFirstGreaterSibling()
    {
        var files = new MemoryFiles();
        files.Files["d365tools.config.json"] = """{"i18n":{"languages":["en"]}}""";
        files.Files["i18n/en.json"] = "{\n  \"b\": {\n    \"a\": \"x\",\n    \"c\": \"y\"\n  },\n  \"d\": {\n    \"a\": \"z\"\n  }\n}\n";

        var inGroup = Plan(files, "b.bb", "t", null).Operations[0].Content;
        var newGroup = Plan(files, "c.a.b", "t", null).Operations[0].Content;
        var first = Plan(files, "a.z", "t", null).Operations[0].Content;
        var last = Plan(files, "e.a", "t", null).Operations[0].Content;

        Assert.AreEqual("{\n  \"b\": {\n    \"a\": \"x\",\n    \"bb\": \"t\",\n    \"c\": \"y\"\n  },\n  \"d\": {\n    \"a\": \"z\"\n  }\n}\n", inGroup);
        Assert.AreEqual("{\n  \"b\": {\n    \"a\": \"x\",\n    \"c\": \"y\"\n  },\n  \"c\": {\n    \"a\": {\n      \"b\": \"t\"\n    }\n  },\n  \"d\": {\n    \"a\": \"z\"\n  }\n}\n", newGroup);
        Assert.IsTrue(first.StartsWith("{\n  \"a\": {\n    \"z\": \"t\"\n  },\n  \"b\"", StringComparison.Ordinal), first);
        Assert.IsTrue(last.EndsWith("  },\n  \"e\": {\n    \"a\": \"t\"\n  }\n}\n", StringComparison.Ordinal), last);
    }

    [TestMethod]
    public void Plan_KeepsNonAsciiTextAndStripsABom()
    {
        var files = new MemoryFiles();
        files.Files["d365tools.config.json"] = """{"i18n":{"languages":["de"]}}""";
        files.Files["i18n/de.json"] = "﻿{\n}\n";

        var content = Plan(files, "a.b", null, "Größe \"x\" <b>", ("de", "Größe \"x\" <b>")).Operations[0].Content;

        Assert.AreEqual("{\n  \"a\": {\n    \"b\": \"Größe \\\"x\\\" <b>\"\n  }\n}\n", content);
    }

    [TestMethod]
    public void Plan_DoesNotWriteBeforeApply()
    {
        var files = Repository.Template();
        var before = files.Files["i18n/en.json"];

        var plan = Plan(files, "account.number.hint", "x", "y");

        Assert.AreEqual(before, files.Files["i18n/en.json"]);
        plan.Apply();
        Assert.AreNotEqual(before, files.Files["i18n/en.json"]);
    }

    [TestMethod]
    public void Plan_InvalidKey_FailsWithTheGeneratorsReason()
    {
        var files = Repository.Template();

        var (code, arguments) = Assertions.Fails(() => Plan(files, "single", "x", "y"));
        Assert.AreEqual("scaffold.i18n.keyInvalid", code);
        Assert.AreEqual("key=single; reason=Key \"single\" needs at least two segments, for example \"app.single\".", arguments);
        Assert.AreEqual("scaffold.i18n.keyInvalid", Assertions.Code(() => Plan(files, "Account.x", "x", "y")));
    }

    [TestMethod]
    public void Plan_FirstSegmentLikeTheKeysClass_Fails()
    {
        Assert.AreEqual("scaffold.i18n.keyInvalid", Assertions.Code(() => Plan(Repository.Template(), "textKeys.x", "x", "y")));
    }

    [TestMethod]
    public void Plan_WithoutKeysClass_AcceptsTheClassName()
    {
        var files = new MemoryFiles();
        files.Files["d365tools.config.json"] = """{"i18n":{"languages":["en"]}}""";
        files.Files["i18n/en.json"] = "{}";

        Assert.AreEqual(1, Plan(files, "textKeys.x", "x", null).Operations.Count);
    }

    [TestMethod]
    public void Plan_LanguageProblems_Fail()
    {
        var files = Repository.Template();

        Assert.AreEqual(("scaffold.i18n.textMissing", "language=de"), Assertions.Fails(() => Plan(files, "a.b", "x", null)));
        Assert.AreEqual(("scaffold.i18n.textMissing", "language=en"), Assertions.Fails(() => Plan(files, "a.b", null, "x")));
        Assert.AreEqual(
            ("scaffold.i18n.languageUnknown", "language=fr; languages=en, de"),
            Assertions.Fails(() => Plan(files, "a.b", "x", "y", ("fr", "z"))));
    }

    [TestMethod]
    public void Plan_PlaceholderMismatch_Fails()
    {
        var files = Repository.Template();

        Assert.AreEqual(
            ("scaffold.i18n.placeholderMismatch", "language=de; expected={a}, {b}; actual={a}"),
            Assertions.Fails(() => Plan(files, "a.b", "{b} and {a} and {a}", "{a}")));
        Assert.AreEqual(
            ("scaffold.i18n.placeholderMismatch", "language=de; expected=(none); actual={a}"),
            Assertions.Fails(() => Plan(files, "a.b", "none {{a}}", "{a}")));
        Assert.AreEqual(2, Plan(files, "a.b", "{b} {a}", "{a} und {b} {a}").Operations.Count);
    }

    [TestMethod]
    public void Plan_ExistingKeyOrConflict_Fails()
    {
        var files = Repository.Template();

        Assert.AreEqual(
            ("scaffold.i18n.keyExists", "key=account.number.tooLong; language=en"),
            Assertions.Fails(() => Plan(files, "account.number.tooLong", "x", "y")));
        Assert.AreEqual(
            ("scaffold.i18n.keyConflict", "key=account.number; language=en"),
            Assertions.Fails(() => Plan(files, "account.number", "x", "y")));
        Assert.AreEqual(
            ("scaffold.i18n.keyConflict", "key=account.number.tooLong.more; language=en"),
            Assertions.Fails(() => Plan(files, "account.number.tooLong.more", "x", "y")));
    }

    [TestMethod]
    public void Plan_KeyOnlyMissingInALaterLanguage_StillFailsForThatLanguage()
    {
        var files = Repository.Template();
        files.Files["i18n/en.json"] = files.Files["i18n/en.json"].Replace("\"tooLong\"", "\"fresh\": \"f\",\n      \"tooLong\"", StringComparison.Ordinal);

        Assert.AreEqual(("scaffold.i18n.keyExists", "key=account.number.fresh; language=en"), Assertions.Fails(() => Plan(files, "account.number.fresh", "x", "y")));
    }

    [TestMethod]
    public void Plan_UnusableFiles_Fail()
    {
        var missing = Repository.Template();
        missing.Files.Remove("i18n/de.json");
        var notAnObject = Repository.Template();
        notAnObject.Files["i18n/de.json"] = "[]";
        var broken = Repository.Template();
        broken.Files["i18n/de.json"] = "{";

        Assert.AreEqual(("scaffold.i18n.fileInvalid", "path=i18n/de.json"), Assertions.Fails(() => Plan(missing, "a.b", "x", "y")));
        Assert.AreEqual("scaffold.i18n.fileInvalid", Assertions.Code(() => Plan(notAnObject, "a.b", "x", "y")));
        Assert.AreEqual("scaffold.i18n.fileInvalid", Assertions.Code(() => Plan(broken, "a.b", "x", "y")));
    }

    [TestMethod]
    public void Plan_WithoutI18nConfiguration_Fails()
    {
        var files = new MemoryFiles();
        files.Files["d365tools.config.json"] = "{}";

        Assert.AreEqual("scaffold.config.sectionMissing", Assertions.Code(() => Plan(files, "a.b", "x", "y")));
    }
}

[TestClass]
public sealed class PcfScaffolderTests
{
    private static ScaffoldPlan Plan(MemoryFiles files, string ns = "Acme", string name = "Greeter") =>
        PcfScaffolder.Plan(new PcfRequest(ns, name), Repository.Project(files));

    [TestMethod]
    public void Plan_CreatesTheControlSkeleton()
    {
        var plan = Plan(Repository.Template());

        CollectionAssert.AreEqual(
            new[]
            {
                "pcf/Greeter/ControlManifest.Input.xml",
                "pcf/Greeter/index.ts",
                "pcf/Greeter/service.ts",
                "pcf/Greeter/tokens.ts",
                "pcf/Greeter/messages.ts",
                "pcf/Greeter/language.ts",
                "pcf/Greeter/generated/ManifestTypes.d.ts",
                "pcf/Greeter/strings/Greeter.1033.resx",
                "pcf/Greeter/strings/Greeter.1031.resx",
                "pcf/test/greeter.test.ts",
            },
            plan.Operations.Select(operation => operation.Path).ToArray());
        Assert.IsTrue(plan.Operations.All(operation => operation.Action == FileAction.Create));
        Golden.Assert("pcf-manifest", plan.Operations[0].Content);
        Golden.Assert("pcf-index", plan.Operations[1].Content);
        Golden.Assert("pcf-messages", plan.Operations[4].Content);
        Golden.Assert("pcf-resx-de", plan.Operations[8].Content);
        Golden.Assert("pcf-test", plan.Operations[9].Content);
    }

    [TestMethod]
    public void Plan_UsesNamespaceAndNameInTheManifest()
    {
        var plan = Plan(Repository.Template(), "Contoso", "WordCounter");

        var manifest = plan.Operations[0].Content;
        StringAssert.Contains(manifest, "namespace=\"Contoso\"", StringComparison.Ordinal);
        StringAssert.Contains(manifest, "constructor=\"WordCounter\"", StringComparison.Ordinal);
        StringAssert.Contains(plan.Operations[4].Content, "translationKey(\"wordCounter.summary\")", StringComparison.Ordinal);
        Assert.AreEqual("pcf/test/word-counter.test.ts", plan.Operations[9].Path);
    }

    [TestMethod]
    public void Plan_ExistingControl_IsNeverOverwritten()
    {
        var files = Repository.Template();
        files.Files["pcf/Greeter/index.ts"] = "x";

        Assert.AreEqual(("scaffold.file.exists", "path=pcf/Greeter/index.ts"), Assertions.Fails(() => Plan(files)));
    }

    [TestMethod]
    public void Plan_ExistingTest_IsNeverOverwritten()
    {
        var files = Repository.Template();
        files.Files["pcf/test/greeter.test.ts"] = "x";

        Assert.AreEqual("scaffold.file.exists", Assertions.Code(() => Plan(files)));
    }

    [TestMethod]
    public void Plan_InvalidNames_Fail()
    {
        var files = Repository.Template();

        Assert.AreEqual(("scaffold.name.notPascalCase", "name=greeter"), Assertions.Fails(() => Plan(files, name: "greeter")));
        Assert.AreEqual(("scaffold.name.notPascalCase", "name=acme"), Assertions.Fails(() => Plan(files, ns: "acme")));
    }
}
