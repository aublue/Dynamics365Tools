// SPDX-License-Identifier: MIT

using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class ValueFormatterTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    [TestMethod]
    public void Format_Null_IsEmpty()
    {
        Assert.AreEqual(string.Empty, ValueFormatter.Format(null, Invariant));
    }

    [TestMethod]
    public void Format_String_IsVerbatim()
    {
        Assert.AreEqual("{x}", ValueFormatter.Format("{x}", German));
    }

    [TestMethod]
    public void Format_Booleans_AreLowerCaseInEveryCulture()
    {
        Assert.AreEqual("true", ValueFormatter.Format(true, German));
        Assert.AreEqual("false", ValueFormatter.Format(false, German));
    }

    [TestMethod]
    public void Format_Double_RoundTripsWithProvider()
    {
        Assert.AreEqual("0.30000000000000004", ValueFormatter.Format(0.1 + 0.2, Invariant));
        Assert.AreEqual("1,5", ValueFormatter.Format(1.5, German));
    }

    [TestMethod]
    public void Format_Float_RoundTripsWithProvider()
    {
        Assert.AreEqual("0.1", ValueFormatter.Format(0.1f, Invariant));
        Assert.AreEqual("2,5", ValueFormatter.Format(2.5f, German));
    }

    [TestMethod]
    public void Format_Formattable_UsesProvider()
    {
        Assert.AreEqual("1234567", ValueFormatter.Format(1234567, German));
        Assert.AreEqual("1,50", ValueFormatter.Format(1.50m, German));
    }

    [TestMethod]
    public void Format_OtherObject_UsesToString()
    {
        Assert.AreEqual("custom", ValueFormatter.Format(new Custom("custom"), Invariant));
    }

    [TestMethod]
    public void Format_ObjectWithNullToString_IsEmpty()
    {
        Assert.AreEqual(string.Empty, ValueFormatter.Format(new Custom(null), Invariant));
    }

    private sealed class Custom(string? text)
    {
        public override string? ToString() => text;
    }
}
