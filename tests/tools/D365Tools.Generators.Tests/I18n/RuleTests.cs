// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.I18n.Rules;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using static D365Tools.Generators.Tests.Support.TestSources;

namespace D365Tools.Generators.Tests.I18n;

[TestClass]
public sealed class RuleTests
{
    private static string[] Check(II18nRule rule, I18nSources sources) =>
        rule.Check(sources).Select(diagnostic => diagnostic.ToString()).ToArray();

    [TestMethod]
    public void KeyFormat_ValidKeys_AreAccepted()
    {
        var sources = Of(Resource("en", "a.b=x", "app.title2=x", "form.mainTab.section1=x", "a.b.a=x"));

        Assert.IsEmpty(Check(new KeyFormatRule(), sources));
    }

    [TestMethod]
    [DataRow("title", "Key \"title\" needs at least two segments, for example \"app.title\".")]
    [DataRow("App.title", "Key \"App.title\" has the invalid segment \"App\"; segments start with a lower-case letter and contain only letters and digits.")]
    [DataRow("app.too_long", "Key \"app.too_long\" has the invalid segment \"too_long\"; segments start with a lower-case letter and contain only letters and digits.")]
    [DataRow("app.1st", "Key \"app.1st\" has the invalid segment \"1st\"; segments start with a lower-case letter and contain only letters and digits.")]
    [DataRow("app..x", "Key \"app..x\" has the invalid segment \"\"; segments start with a lower-case letter and contain only letters and digits.")]
    [DataRow("app.x-y", "Key \"app.x-y\" has the invalid segment \"x-y\"; segments start with a lower-case letter and contain only letters and digits.")]
    [DataRow("app.form.form", "Key \"app.form.form\" repeats the segment \"form\" directly below itself, which generated C# cannot express.")]
    public void KeyFormat_InvalidKey_IsReported(string key, string message)
    {
        var diagnostics = new KeyFormatRule().Check(Of(Resource("en", key + "=x"))).ToArray();

        Assert.HasCount(1, diagnostics);
        Assert.AreEqual(new Diagnostic(DiagnosticCodes.I18nInvalidKey, message, "i18n/en.json"), diagnostics[0]);
    }

    [TestMethod]
    public void KeyFormat_FirstSegmentNamedLikeKeysClass_IsReported()
    {
        var diagnostics = new KeyFormatRule("TextKeys").Check(Of(Resource("en", "textKeys.a=x", "app.textKeys=x", "textKeysX.a=x"))).ToArray();

        Assert.HasCount(1, diagnostics);
        Assert.AreEqual(
            "i18n/en.json: error generator.i18n.invalidKey: Key \"textKeys.a\" starts with the segment \"textKeys\", which generated C# would name like its keys class \"TextKeys\" (CS0542); rename the segment or the class.",
            diagnostics[0].ToString());
    }

    [TestMethod]
    public void KeyFormat_WithoutKeysClass_AcceptsAnyFirstSegment()
    {
        Assert.IsEmpty(Check(new KeyFormatRule(), Of(Resource("en", "textKeys.a=x"))));
    }

    [TestMethod]
    public void KeyFormat_KeyInSeveralLanguages_IsReportedOnceAtFirstFile()
    {
        var sources = Of(Resource("en", "Bad.key=x", "ok.key=x"), Resource("de", "Bad.key=x", "Other.key=x"));

        var files = new KeyFormatRule().Check(sources).Select(d => d.File + " " + d.Message[..12]).ToArray();

        CollectionAssert.AreEqual(new[] { "i18n/en.json Key \"Bad.key", "i18n/de.json Key \"Other.k" }, files);
    }

    [TestMethod]
    public void Duplicate_SameKeyTwiceInOneLanguage_IsReportedOncePerKeySorted()
    {
        var sources = Of(Resource("en", "b.x=1", "a.x=1", "b.x=2", "a.x=2", "a.x=3", "c.x=1"), Resource("de", "a.x=1"));

        CollectionAssert.AreEqual(
            new[]
            {
                "i18n/en.json: error generator.i18n.duplicateKey: Key \"a.x\" is defined more than once in language \"en\".",
                "i18n/en.json: error generator.i18n.duplicateKey: Key \"b.x\" is defined more than once in language \"en\".",
            },
            Check(new DuplicateKeyRule(), sources));
    }

    [TestMethod]
    public void Conflict_KeyThatIsAlsoAGroup_IsReported()
    {
        var sources = Of(Resource("en", "a.b=1", "a.b.c.d=2", "a.bc=3", "x.y=4"), Resource("de", "a.b.c=1", "a.b.c.d=2"));

        CollectionAssert.AreEqual(
            new[]
            {
                "i18n/en.json: error generator.i18n.keyConflict: Key \"a.b\" is a text and a group of other keys in language \"en\".",
                "i18n/de.json: error generator.i18n.keyConflict: Key \"a.b.c\" is a text and a group of other keys in language \"de\".",
            },
            Check(new KeyConflictRule(), sources));
    }

    [TestMethod]
    public void Conflict_EmptyKeyAndLeadingDot_IsReported()
    {
        var sources = Of(Resource("en", "=1", ".x=2"));

        Assert.HasCount(1, Check(new KeyConflictRule(), sources));
    }

    [TestMethod]
    public void Missing_KeysAbsentInALanguage_AreReportedPerLanguageSorted()
    {
        var sources = Of(Resource("en", "b.x=1", "a.x=1", "e.x=1"), Resource("de", "d.x=1", "c.x=1", "b.x=1"));

        CollectionAssert.AreEqual(
            new[]
            {
                "i18n/en.json: error generator.i18n.missingTranslation: Key \"c.x\" is missing in language \"en\".",
                "i18n/en.json: error generator.i18n.missingTranslation: Key \"d.x\" is missing in language \"en\".",
                "i18n/de.json: error generator.i18n.missingTranslation: Key \"a.x\" is missing in language \"de\".",
                "i18n/de.json: error generator.i18n.missingTranslation: Key \"e.x\" is missing in language \"de\".",
            },
            Check(new MissingTranslationRule(), sources));
    }

    [TestMethod]
    public void Placeholders_SameNamesInAnyOrder_AreAccepted()
    {
        var sources = Of(Resource("en", "a.x={a} and {b}"), Resource("de", "a.x={b} und {a} {a}"));

        Assert.IsEmpty(Check(new PlaceholderRule(), sources));
    }

    [TestMethod]
    public void Placeholders_DifferentNames_AreReportedAgainstDefaultLanguageSorted()
    {
        var sources = Of(
            Resource("en", "b.x={a}", "a.x=none", "c.x={c}", "only.en={x}"),
            Resource("de", "c.x={c}", "b.x={a} {b}", "a.x={z}", "only.de={y}"),
            Resource("fr", "b.x=rien", "b.x={a}"));

        CollectionAssert.AreEqual(
            new[]
            {
                "i18n/de.json: error generator.i18n.placeholderMismatch: Key \"a.x\" uses the placeholders {z} in language \"de\" but (none) in the default language \"en\".",
                "i18n/de.json: error generator.i18n.placeholderMismatch: Key \"b.x\" uses the placeholders {a}, {b} in language \"de\" but {a} in the default language \"en\".",
                "i18n/fr.json: error generator.i18n.placeholderMismatch: Key \"b.x\" uses the placeholders (none) in language \"fr\" but {a} in the default language \"en\".",
            },
            Check(new PlaceholderRule(), sources));
    }

    [TestMethod]
    public void Unused_KeysWithoutReference_AreReportedExceptPublicOnes()
    {
        var usage = Substitute.For<IKeyUsage>();
        usage.IsUsed("used.key").Returns(true);
        var sources = Of(
            Resource("en", "used.key=1", "unused.key=2", "public.api=3", "publicity.key=4", "public.api=5"),
            Resource("de", "other.key=1"));

        CollectionAssert.AreEqual(
            new[]
            {
                "i18n/en.json: error generator.i18n.unusedKey: Key \"publicity.key\" is not used by any reference file; use its generated constant, remove it, or move it below \"public\" if only the Translate API uses it.",
                "i18n/en.json: error generator.i18n.unusedKey: Key \"unused.key\" is not used by any reference file; use its generated constant, remove it, or move it below \"public\" if only the Translate API uses it.",
            },
            Check(new UnusedKeyRule(usage), sources));
        usage.DidNotReceive().IsUsed("public.api");
    }
}
