// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class TranslatorTests
{
    private static readonly TranslationArguments Field = TranslationArguments.Empty.With("field", "Name");

    private readonly ILanguageProvider _languageProvider = Substitute.For<ILanguageProvider>();
    private readonly ITranslationDiagnostics _diagnostics = Substitute.For<ITranslationDiagnostics>();

    [TestMethod]
    public void Translate_UsesProviderLanguage()
    {
        _languageProvider.GetLanguage().Returns("de");

        var text = CreateTranslator().Translate(TestKeys.Required, Field);

        Assert.AreEqual("Name ist ein Pflichtfeld.", text);
        _languageProvider.Received(1).GetLanguage();
    }

    [TestMethod]
    public void Translate_ExplicitLanguage_DoesNotResolveUserLanguage()
    {
        var text = CreateTranslator().Translate("de", TestKeys.Required, Field);

        Assert.AreEqual("Name ist ein Pflichtfeld.", text);
        _languageProvider.DidNotReceive().GetLanguage();
    }

    [TestMethod]
    public void Constructor_DoesNotResolveUserLanguage()
    {
        _ = CreateTranslator();

        _languageProvider.DidNotReceive().GetLanguage();
    }

    [TestMethod]
    public void Translate_MostSpecificLanguage_IsNotReported()
    {
        var text = CreateTranslator().Translate("de-AT", TestKeys.Regional, TranslationArguments.Empty);

        Assert.AreEqual("Österreichisch", text);
        _diagnostics.DidNotReceiveWithAnyArgs().TranslationMissing(default, default!, default);
    }

    [TestMethod]
    public void Translate_BaseLanguage_IsNotReported()
    {
        var text = CreateTranslator().Translate("de-AT", TestKeys.Required, Field);

        Assert.AreEqual("Name ist ein Pflichtfeld.", text);
        _diagnostics.DidNotReceiveWithAnyArgs().TranslationMissing(default, default!, default);
    }

    [TestMethod]
    public void Translate_FallbackLanguage_IsReported()
    {
        var arguments = Field.With("max", 100);

        var text = CreateTranslator().Translate("de-AT", TestKeys.TooLong, arguments);

        Assert.AreEqual("Name is too long (max. 100).", text);
        _diagnostics.Received(1).TranslationMissing(TestKeys.TooLong, "de-at", "en");
    }

    [TestMethod]
    public void Translate_UnsupportedLanguage_IsReportedWithFallback()
    {
        var text = CreateTranslator().Translate("fr", TestKeys.Regional, TranslationArguments.Empty);

        Assert.AreEqual("English", text);
        _diagnostics.Received(1).TranslationMissing(TestKeys.Regional, "fr", "en");
    }

    [TestMethod]
    public void Translate_FallbackLanguageRequested_IsNotReported()
    {
        var text = CreateTranslator().Translate("EN", TestKeys.Regional, TranslationArguments.Empty);

        Assert.AreEqual("English", text);
        _diagnostics.DidNotReceiveWithAnyArgs().TranslationMissing(default, default!, default);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void Translate_NoLanguage_UsesFallbackWithoutReport(string? language)
    {
        var text = CreateTranslator().Translate(language, TestKeys.Regional, TranslationArguments.Empty);

        Assert.AreEqual("English", text);
        _diagnostics.DidNotReceiveWithAnyArgs().TranslationMissing(default, default!, default);
    }

    [TestMethod]
    public void Translate_UnknownKey_ReturnsKeyAndReports()
    {
        var text = CreateTranslator().Translate("de", TestKeys.Unknown, Field);

        Assert.AreEqual("does.not.exist", text);
        _diagnostics.Received(1).TranslationMissing(TestKeys.Unknown, "de", null);
    }

    [TestMethod]
    public void Translate_UnknownKeyWithoutLanguage_ReportsFallbackAsRequested()
    {
        _ = CreateTranslator().Translate(null, TestKeys.Unknown, TranslationArguments.Empty);

        _diagnostics.Received(1).TranslationMissing(TestKeys.Unknown, "en", null);
    }

    [TestMethod]
    public void Translate_WithoutDiagnostics_StillFallsBack()
    {
        var translator = new Translator(new TestCatalog(), _languageProvider);

        Assert.AreEqual("does.not.exist", translator.Translate("de", TestKeys.Unknown, TranslationArguments.Empty));
        Assert.AreEqual("English", translator.Translate("fr", TestKeys.Regional, TranslationArguments.Empty));
    }

    [TestMethod]
    public void Translate_CustomFallbackLanguage_IsUsed()
    {
        var translator = new Translator(
            new TestCatalog(),
            _languageProvider,
            new TranslatorOptions { FallbackLanguage = " DE ", Diagnostics = _diagnostics });

        var text = translator.Translate("fr", TestKeys.Regional, TranslationArguments.Empty);

        Assert.AreEqual("Deutsch", text);
        _diagnostics.Received(1).TranslationMissing(TestKeys.Regional, "fr", "de");
    }

    [TestMethod]
    public void Translate_UsesConfiguredFormatProvider()
    {
        var translator = new Translator(
            new TestCatalog(),
            _languageProvider,
            new TranslatorOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") });
        var arguments = Field.With("max", 1.5);

        Assert.AreEqual("Name is too long (max. 1,5).", translator.Translate("en", TestKeys.TooLong, arguments));
    }

    [TestMethod]
    public void Translate_DefaultFormatProvider_IsInvariant()
    {
        var arguments = Field.With("max", 1.5);

        Assert.AreEqual("Name is too long (max. 1.5).", CreateTranslator().Translate("en", TestKeys.TooLong, arguments));
    }

    [TestMethod]
    public void Translate_NullArguments_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(
            () => CreateTranslator().Translate("en", TestKeys.Regional, null!));

        Assert.AreEqual("arguments", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullCatalog_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new Translator(null!, _languageProvider));

        Assert.AreEqual("catalog", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLanguageProvider_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new Translator(new TestCatalog(), null!));

        Assert.AreEqual("languageProvider", exception.ParamName);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    public void Constructor_BlankFallback_ThrowsArgument(string? fallback)
    {
        var options = new TranslatorOptions { FallbackLanguage = fallback! };

        var exception = Assert.ThrowsExactly<ArgumentException>(
            () => new Translator(new TestCatalog(), _languageProvider, options));

        Assert.AreEqual("options", exception.ParamName);
        Assert.StartsWith("The fallback language must not be blank.", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_NullFormatProvider_ThrowsArgumentNull()
    {
        var options = new TranslatorOptions { FormatProvider = null! };

        var exception = Assert.ThrowsExactly<ArgumentNullException>(
            () => new Translator(new TestCatalog(), _languageProvider, options));

        Assert.AreEqual("options", exception.ParamName);
    }

    [TestMethod]
    public void Options_Defaults()
    {
        var options = new TranslatorOptions();

        Assert.AreEqual("en", options.FallbackLanguage);
        Assert.AreEqual(TranslatorOptions.DefaultFallbackLanguage, options.FallbackLanguage);
        Assert.AreSame(CultureInfo.InvariantCulture, options.FormatProvider);
        Assert.IsNull(options.Diagnostics);
    }

    private Translator CreateTranslator() =>
        new(new TestCatalog(), _languageProvider, new TranslatorOptions { Diagnostics = _diagnostics });
}
