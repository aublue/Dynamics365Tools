// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class TemplateFormatterTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void Format_UsesTheGivenFormatProvider()
    {
        var arguments = TranslationArguments.Empty.With("amount", 1234.5).With("price", 2.5m);

        var text = TemplateFormatter.Format("{amount} / {price}", arguments, CultureInfo.GetCultureInfo("de-DE"));

        Assert.AreEqual("1234,5 / 2,5", text);
    }

    [TestMethod]
    public void Format_DateWithInvariantCulture_IsCultureIndependent()
    {
        var arguments = TranslationArguments.Empty.With("date", new DateTime(2026, 12, 9, 14, 30, 0, DateTimeKind.Utc));

        Assert.AreEqual("On 12/09/2026 14:30:00", TemplateFormatter.Format("On {date}", arguments, Invariant));
    }

    [TestMethod]
    public void Format_EmptyTemplate_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, TemplateFormatter.Format(string.Empty, TranslationArguments.Empty, Invariant));
    }

    [TestMethod]
    [DataRow("{", "{")]
    [DataRow("}", "}")]
    [DataRow("{{", "{")]
    [DataRow("}}", "}")]
    [DataRow("{a", "{a")]
    [DataRow("{a}", "1")]
    [DataRow("x{a}", "x1")]
    [DataRow("{a}x", "1x")]
    [DataRow("{a}{a}", "11")]
    [DataRow("{}", "{}")]
    public void Format_Boundaries(string template, string expected)
    {
        var arguments = TranslationArguments.Empty.With("a", 1);

        Assert.AreEqual(expected, TemplateFormatter.Format(template, arguments, Invariant));
    }

    [TestMethod]
    public void Format_NullTemplate_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(
            () => TemplateFormatter.Format(null!, TranslationArguments.Empty, Invariant));

        Assert.AreEqual("template", exception.ParamName);
    }

    [TestMethod]
    public void Format_NullArguments_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => TemplateFormatter.Format("x", null!, Invariant));

        Assert.AreEqual("arguments", exception.ParamName);
    }

    [TestMethod]
    public void Format_NullFormatProvider_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(
            () => TemplateFormatter.Format("x", TranslationArguments.Empty, null!));

        Assert.AreEqual("formatProvider", exception.ParamName);
    }
}
