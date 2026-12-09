// SPDX-License-Identifier: AGPL-3.0-only

using Acme.Sample;
using Acme.Texts;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Contract.Tests;

[TestClass]
public sealed class GeneratedCatalogTests
{
    private static Translator CreateTranslator(string language) =>
        new(TextCatalog.Instance, new FixedLanguage(language));

    [TestMethod]
    public void Keys_HaveTheirDottedValue()
    {
        Assert.AreEqual("account.validation.creditLimit", AccountMessages.CreditLimit.Value);
        Assert.AreEqual("public.status.active", TextKeys.Public.Status.Active.Value);
        Assert.IsTrue(TextKeys.Public.Status.Active.IsPublic);
    }

    [TestMethod]
    public void Catalog_TranslatesWithPlaceholders()
    {
        var arguments = TranslationArguments.Create(new("name", "Contoso"), new("limit", 1000));

        Assert.AreEqual(
            "Das Kreditlimit von Contoso darf 1000 nicht überschreiten.",
            CreateTranslator("de").Translate(AccountMessages.CreditLimit, arguments));
    }

    [TestMethod]
    public void Catalog_KeepsEscapedTextsVerbatim()
    {
        var translator = CreateTranslator("en");

        Assert.AreEqual("Account <details> & more */", translator.Translate(AccountMessages.Title, TranslationArguments.Empty));
        Assert.AreEqual(
            "Line one\nLine two with {braces} and a \\ backslash.",
            translator.Translate(TextKeys.Dialog.Confirm, TranslationArguments.Empty));
    }

    [TestMethod]
    public void Catalog_FallsBackToDefaultLanguage()
    {
        var options = new TranslatorOptions { FallbackLanguage = TextCatalog.DefaultLanguage };
        var translator = new Translator(TextCatalog.Instance, new FixedLanguage("fr"), options);

        Assert.AreEqual("Enter an account name.", translator.Translate(AccountMessages.NameRequired, TranslationArguments.Empty));
    }
}

internal sealed class FixedLanguage(string language) : ILanguageProvider
{
    public string? GetLanguage() => language;
}
