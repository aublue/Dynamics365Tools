// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.Validation.Tests;

[TestClass]
public sealed class ValidationTypesTests
{
    private static readonly TranslationKey Key = new TranslationKey("a.b");

    [TestMethod]
    public void Limits_Default_FollowTheAgreedBudget()
    {
        var limits = ValidationLimits.Default;

        Assert.AreEqual(TimeSpan.FromSeconds(2), limits.Timeout);
        Assert.AreEqual(1_000_000, limits.MaxStatements);
        Assert.AreEqual(64, limits.MaxRecursionDepth);
        Assert.AreEqual(32L * 1024 * 1024, limits.MaxMemoryBytes);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), limits.RegexTimeout);
    }

    [TestMethod]
    public void Limits_AcceptTheSmallestPositiveValues()
    {
        var limits = new ValidationLimits(TimeSpan.FromTicks(1), 1, 1, 1, TimeSpan.FromTicks(1));

        Assert.AreEqual(1, limits.MaxStatements);
        Assert.AreEqual(1, limits.MaxRecursionDepth);
        Assert.AreEqual(1L, limits.MaxMemoryBytes);
        Assert.AreEqual(TimeSpan.FromTicks(1), limits.Timeout);
        Assert.AreEqual(TimeSpan.FromTicks(1), limits.RegexTimeout);
    }

    [TestMethod]
    public void Limits_RejectZero()
    {
        var one = TimeSpan.FromSeconds(1);
        Assert.AreEqual("timeout", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ValidationLimits(TimeSpan.Zero, 1, 1, 1, one)).ParamName);
        Assert.AreEqual("maxStatements", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ValidationLimits(one, 0, 1, 1, one)).ParamName);
        Assert.AreEqual("maxRecursionDepth", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ValidationLimits(one, 1, 0, 1, one)).ParamName);
        Assert.AreEqual("maxMemoryBytes", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ValidationLimits(one, 1, 1, 0, one)).ParamName);
        Assert.AreEqual("regexTimeout", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ValidationLimits(one, 1, 1, 1, TimeSpan.Zero)).ParamName);
    }

    [TestMethod]
    public void Script_KeepsItsName()
    {
        Assert.AreEqual(ValidationScript.DefaultName, ValidationScript.FromSource("1").Name);
        Assert.AreEqual("rules.js", ValidationScript.FromSource("1", "rules.js").Name);
        Assert.AreEqual("x.js", ValidationScript.FromEmbeddedResource(typeof(Bundles).Assembly, "x.js").Name);
        Assert.AreEqual(ValidationScript.DefaultName, ValidationScript.FromEmbeddedResource(typeof(Bundles).Assembly).Name);
    }

    [TestMethod]
    public void Script_RejectsNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ValidationScript.FromSource(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ValidationScript.FromSource("1", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ValidationScript.FromEmbeddedResource(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ValidationScript.FromEmbeddedResource(typeof(Bundles).Assembly, null!));
    }

    [TestMethod]
    public void Script_IsParsedOnceAndShared()
    {
        var script = Bundles.Load(Bundles.Account);

        var first = script.Prepared.Program;
        var second = script.Prepared.Program;

        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void Failure_ToError_AddsTheColumn()
    {
        var error = new ValidationFailure(Key, TranslationArguments.Create(new TranslationArgument("max", 3d)), "name").ToError();

        Assert.AreEqual(Key, error.Key);
        Assert.IsTrue(error.Arguments.TryGetValue("max", out var max));
        Assert.AreEqual(3d, max);
        Assert.IsTrue(error.Arguments.TryGetValue(ValidationFailure.FieldArgument, out var field));
        Assert.AreEqual("name", field);
    }

    [TestMethod]
    public void Failure_ToError_KeepsAFieldArgumentOfTheRule()
    {
        var arguments = TranslationArguments.Create(new TranslationArgument("field", "label"));

        var error = new ValidationFailure(Key, arguments, "name").ToError();

        Assert.AreSame(arguments, error.Arguments);
    }

    [TestMethod]
    public void Failure_ToError_WithoutColumn_KeepsTheArguments()
    {
        var error = new ValidationFailure(Key, TranslationArguments.Empty, null).ToError();

        Assert.AreSame(TranslationArguments.Empty, error.Arguments);
    }

    [TestMethod]
    public void Failure_RejectsNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ValidationFailure(Key, null!, null));
    }

    [TestMethod]
    public void Catalog_Including_PrefersTheProjectCatalog()
    {
        var project = new InMemoryTranslationCatalog(new[]
        {
            new TranslationEntry("en", ValidationTextKeys.Validation.Required, "Fill it in."),
            new TranslationEntry("en", Key, "Custom."),
        });
        var catalog = ValidationTextCatalog.Including(project);

        Assert.IsTrue(catalog.TryGetTemplate("en", ValidationTextKeys.Validation.Required, out var required));
        Assert.AreEqual("Fill it in.", required);
        Assert.IsTrue(catalog.TryGetTemplate("en", Key, out var custom));
        Assert.AreEqual("Custom.", custom);
        Assert.IsTrue(catalog.TryGetTemplate("de", ValidationTextKeys.Validation.Required, out var fallback));
        Assert.AreEqual("Geben Sie einen Wert ein.", fallback);
        Assert.IsFalse(catalog.TryGetTemplate("en", new TranslationKey("x.y"), out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => ValidationTextCatalog.Including(null!));
    }

    [TestMethod]
    [DataRow("en", "No validation rules exist for the table account. Contact your administrator.", "The validation rules could not be run. Contact your administrator.")]
    [DataRow("de", "Für die Tabelle account gibt es keine Validierungsregeln. Wenden Sie sich an Ihren Administrator.", "Die Validierungsregeln konnten nicht ausgeführt werden. Wenden Sie sich an Ihren Administrator.")]
    public void Catalog_HasTheHostTextsInEveryLanguage(string language, string unknownTable, string scriptFailed)
    {
        var translator = new Translator(ValidationTextCatalog.Instance, Substitute.For<ILanguageProvider>());

        Assert.AreEqual(unknownTable, translator.Translate(language, ValidationTextKeys.Validation.UnknownTable, TranslationArguments.Create(new TranslationArgument("table", "account"))));
        Assert.AreEqual(scriptFailed, translator.Translate(language, ValidationTextKeys.Validation.ScriptFailed, TranslationArguments.Empty));
    }
}
