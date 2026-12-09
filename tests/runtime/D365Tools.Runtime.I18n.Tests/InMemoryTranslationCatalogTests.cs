// SPDX-License-Identifier: MIT

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class InMemoryTranslationCatalogTests
{
    private static readonly TranslationKey First = new("a.first");
    private static readonly TranslationKey Second = new("a.second");

    [TestMethod]
    public void TryGetTemplate_FindsEntriesPerLanguage()
    {
        var catalog = new InMemoryTranslationCatalog(
        [
            new TranslationEntry("en", First, "one"),
            new TranslationEntry("en", Second, "two"),
            new TranslationEntry("de", First, "eins"),
        ]);

        Assert.IsTrue(catalog.TryGetTemplate("en", First, out var english));
        Assert.AreEqual("one", english);
        Assert.IsTrue(catalog.TryGetTemplate("en", Second, out var second));
        Assert.AreEqual("two", second);
        Assert.IsTrue(catalog.TryGetTemplate("de", First, out var german));
        Assert.AreEqual("eins", german);
    }

    [TestMethod]
    public void TryGetTemplate_NormalizesLanguages()
    {
        var catalog = new InMemoryTranslationCatalog([new TranslationEntry(" DE_at ", First, "servus")]);

        Assert.IsTrue(catalog.TryGetTemplate("de-AT", First, out var text));
        Assert.AreEqual("servus", text);
    }

    [TestMethod]
    public void TryGetTemplate_Missing_ReturnsFalseAndNull()
    {
        var catalog = new InMemoryTranslationCatalog([new TranslationEntry("en", First, "one")]);

        Assert.IsFalse(catalog.TryGetTemplate("de", First, out var unknownLanguage));
        Assert.IsNull(unknownLanguage);
        Assert.IsFalse(catalog.TryGetTemplate("en", Second, out var unknownKey));
        Assert.IsNull(unknownKey);
    }

    [TestMethod]
    public void Constructor_NullEntries_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new InMemoryTranslationCatalog(null!));

        Assert.AreEqual("entries", exception.ParamName);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void Constructor_BlankLanguage_ThrowsArgument(string? language)
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(
            () => new InMemoryTranslationCatalog([new TranslationEntry(language!, First, "x")]));

        Assert.AreEqual("entry", exception.ParamName);
        Assert.StartsWith("An entry needs a language.", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_Duplicate_ThrowsArgument()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new InMemoryTranslationCatalog(
            [
                new TranslationEntry("en", First, "x"),
                new TranslationEntry("EN", First, "y"),
            ]));
    }

    [TestMethod]
    public void Constructor_NullTemplate_ThrowsArgumentNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new InMemoryTranslationCatalog([new TranslationEntry("en", First, null!)]));
    }
}
