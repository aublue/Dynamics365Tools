// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Errors.Tests;

[TestClass]
public sealed class D365ErrorTests
{
    private static readonly TranslationKey Required = new("validation.required");

    [TestMethod]
    public void Constructor_KeepsKeyAndArguments()
    {
        var arguments = TranslationArguments.Empty.With("field", "Name");

        var error = new D365Error(Required, arguments);

        Assert.AreEqual(Required, error.Key);
        Assert.AreSame(arguments, error.Arguments);
    }

    [TestMethod]
    public void ErrorCode_IsKeyValue()
    {
        var error = new D365Error(Required);

        Assert.AreEqual("validation.required", error.ErrorCode);
        Assert.AreEqual("validation.required", error.ToString());
    }

    [TestMethod]
    public void Constructor_WithoutArguments_HasEmptyArguments()
    {
        Assert.AreSame(TranslationArguments.Empty, new D365Error(Required).Arguments);
    }

    [TestMethod]
    public void Constructor_ParamsArguments_KeepsTypedValues()
    {
        var error = new D365Error(Required, new TranslationArgument("field", "Name"), new TranslationArgument("max", 10));

        Assert.HasCount(2, error.Arguments);
        Assert.IsTrue(error.Arguments.TryGetValue("max", out var max));
        Assert.AreEqual(10, max);
    }

    [TestMethod]
    public void Constructor_DefaultKey_ThrowsArgument()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => new D365Error(default(TranslationKey)));

        Assert.AreEqual("key", exception.ParamName);
        Assert.StartsWith("An error needs a key.", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_NullArguments_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new D365Error(Required, (TranslationArguments)null!));

        Assert.AreEqual("arguments", exception.ParamName);
    }
}
