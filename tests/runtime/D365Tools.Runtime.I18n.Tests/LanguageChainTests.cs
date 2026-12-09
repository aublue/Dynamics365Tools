// SPDX-License-Identifier: MIT

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class LanguageChainTests
{
    [TestMethod]
    [DataRow(null, "")]
    [DataRow("", "")]
    [DataRow("  ", "")]
    [DataRow(" De_AT ", "de-at")]
    [DataRow("EN", "en")]
    public void Normalize_LowerCasesTrimsAndUsesHyphens(string? input, string expected)
    {
        Assert.AreEqual(expected, LanguageChain.Normalize(input));
    }

    [TestMethod]
    public void Build_RegionalTag_AddsBaseAndFallback()
    {
        var chain = LanguageChain.Build("de-at", "en", out var ownCount);

        Assert.AreEqual("de-at,de,en", string.Join(",", chain));
        Assert.AreEqual(2, ownCount);
    }

    [TestMethod]
    public void Build_ThreeSubtags_StripsOneAtATime()
    {
        var chain = LanguageChain.Build("zh-hant-tw", "en", out var ownCount);

        Assert.AreEqual("zh-hant-tw,zh-hant,zh,en", string.Join(",", chain));
        Assert.AreEqual(3, ownCount);
    }

    [TestMethod]
    public void Build_FallbackItself_IsNotRepeated()
    {
        var chain = LanguageChain.Build("en", "en", out var ownCount);

        Assert.AreEqual("en", string.Join(",", chain));
        Assert.AreEqual(1, ownCount);
    }

    [TestMethod]
    public void Build_RegionalFallback_EndsWithFallback()
    {
        var chain = LanguageChain.Build("en-gb", "en", out var ownCount);

        Assert.AreEqual("en-gb,en", string.Join(",", chain));
        Assert.AreEqual(2, ownCount);
    }
}
