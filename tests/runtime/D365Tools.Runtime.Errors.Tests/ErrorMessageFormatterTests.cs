// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.Errors.Tests;

[TestClass]
public sealed class ErrorMessageFormatterTests
{
    private static readonly TranslationKey Required = new("validation.required");

    private readonly ITranslator _translator = Substitute.For<ITranslator>();
    private readonly D365Error _error = new(Required, new TranslationArgument("field", "Name"));

    [TestMethod]
    public void Format_AppendsErrorCode()
    {
        _translator.Translate(Required, _error.Arguments).Returns("Name is required.");

        Assert.AreEqual("Name is required. (validation.required)", ErrorMessageFormatter.Format(_translator, _error));
    }

    [TestMethod]
    public void Format_MissingTranslation_IsErrorCodeOnly()
    {
        _translator.Translate(Required, _error.Arguments).Returns("validation.required");

        Assert.AreEqual("validation.required", ErrorMessageFormatter.Format(_translator, _error));
    }

    [TestMethod]
    public void Format_Language_PassesLanguage()
    {
        _translator.Translate("de", Required, _error.Arguments).Returns("Name ist ein Pflichtfeld.");

        Assert.AreEqual(
            "Name ist ein Pflichtfeld. (validation.required)",
            ErrorMessageFormatter.Format(_translator, "de", _error));
    }

    [TestMethod]
    public void Format_LanguageMissingTranslation_IsErrorCodeOnly()
    {
        _translator.Translate("de", Required, _error.Arguments).Returns("validation.required");

        Assert.AreEqual("validation.required", ErrorMessageFormatter.Format(_translator, "de", _error));
    }

    [TestMethod]
    public void Format_WithRealTranslator_UsesCatalog()
    {
        var catalog = new InMemoryTranslationCatalog(
        [
            new TranslationEntry("en", Required, "{field} is required."),
            new TranslationEntry("de", Required, "{field} ist ein Pflichtfeld."),
        ]);
        var languageProvider = Substitute.For<ILanguageProvider>();
        languageProvider.GetLanguage().Returns("de-AT");

        var message = ErrorMessageFormatter.Format(new Translator(catalog, languageProvider), _error);

        Assert.AreEqual("Name ist ein Pflichtfeld. (validation.required)", message);
    }

    [TestMethod]
    public void Format_NullArguments_Throw()
    {
        Assert.AreEqual("translator", Assert.ThrowsExactly<ArgumentNullException>(() => ErrorMessageFormatter.Format(null!, _error)).ParamName);
        Assert.AreEqual("error", Assert.ThrowsExactly<ArgumentNullException>(() => ErrorMessageFormatter.Format(_translator, null!)).ParamName);
        Assert.AreEqual("translator", Assert.ThrowsExactly<ArgumentNullException>(() => ErrorMessageFormatter.Format(null!, "de", _error)).ParamName);
        Assert.AreEqual("error", Assert.ThrowsExactly<ArgumentNullException>(() => ErrorMessageFormatter.Format(_translator, "de", null!)).ParamName);
    }
}
