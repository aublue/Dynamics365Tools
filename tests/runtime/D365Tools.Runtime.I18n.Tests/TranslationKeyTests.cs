// SPDX-License-Identifier: MIT

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class TranslationKeyTests
{
    [TestMethod]
    public void Constructor_ValidKey_KeepsValue()
    {
        var key = new TranslationKey("validation.required");

        Assert.AreEqual("validation.required", key.Value);
        Assert.AreEqual("validation.required", key.ToString());
    }

    [TestMethod]
    public void Constructor_SingleSegment_IsValid()
    {
        Assert.AreEqual("regional", new TranslationKey("regional").Value);
    }

    [TestMethod]
    public void Constructor_Null_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new TranslationKey(null!));

        Assert.AreEqual("value", exception.ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(".")]
    [DataRow(".a")]
    [DataRow("a.")]
    [DataRow("a..b")]
    public void Constructor_EmptySegment_ThrowsArgument(string value)
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => new TranslationKey(value));

        Assert.AreEqual("value", exception.ParamName);
        Assert.StartsWith("A translation key needs non-empty, dot-separated segments.", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Default_HasEmptyValue()
    {
        Assert.AreEqual(string.Empty, default(TranslationKey).Value);
        Assert.AreEqual(string.Empty, default(TranslationKey).ToString());
    }

    [TestMethod]
    [DataRow("public.translate.greeting", true)]
    [DataRow("public.x", true)]
    [DataRow("publicx.y", false)]
    [DataRow("Public.x", false)]
    [DataRow("internal.public.x", false)]
    [DataRow("public", false)]
    public void IsPublic_DependsOnPrefix(string value, bool expected)
    {
        Assert.AreEqual(expected, new TranslationKey(value).IsPublic);
    }

    [TestMethod]
    public void IsPublic_Default_IsFalse()
    {
        Assert.IsFalse(default(TranslationKey).IsPublic);
    }

    [TestMethod]
    public void Equality_IsOrdinalByValue()
    {
        var first = new TranslationKey("a.b");
        var same = new TranslationKey("a.b");
        var other = new TranslationKey("a.B");

        Assert.IsTrue(first.Equals(same));
        Assert.IsTrue(first == same);
        Assert.IsFalse(first != same);
        Assert.IsFalse(first.Equals(other));
        Assert.IsFalse(first == other);
        Assert.IsTrue(first != other);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
    }

    [TestMethod]
    public void EqualsObject_ComparesOnlyKeys()
    {
        var key = new TranslationKey("a.b");

        Assert.IsTrue(key.Equals((object)new TranslationKey("a.b")));
        Assert.IsFalse(key.Equals((object)new TranslationKey("a.c")));
        Assert.IsFalse(key.Equals("a.b"));
        Assert.IsFalse(key.Equals(null));
    }

    [TestMethod]
    public void Default_EqualsOnlyDefault()
    {
        Assert.IsTrue(default(TranslationKey) == default(TranslationKey));
        Assert.IsTrue(default(TranslationKey) != new TranslationKey("a"));
        Assert.AreEqual(default(TranslationKey).GetHashCode(), default(TranslationKey).GetHashCode());
    }
}
