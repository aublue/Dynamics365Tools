// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Generators.Modules.EarlyBound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Modules;

[TestClass]
public sealed class CSharpNamesTests
{
    [TestMethod]
    [DataRow("acme_Project", "Acme_Project")]
    [DataRow("Account", "Account")]
    [DataRow("x", "X")]
    public void Pascal_UpperCasesTheFirstCharacterOnly(string name, string expected)
    {
        Assert.AreEqual(expected, CSharpNames.Pascal(name));
    }

    [TestMethod]
    [DataRow("Active", 1, "Active")]
    [DataRow("in progress", 1, "InProgress")]
    [DataRow("  Customer-facing (new)  ", 1, "CustomerFacingNew")]
    [DataRow("R&D", 1, "RD")]
    [DataRow("1st Review", 1, "_1stReview")]
    [DataRow("Größe", 1, "Größe")]
    [DataRow("inAPP", 1, "InAPP")]
    [DataRow("---", 7, "Value7")]
    [DataRow("", 100000000, "Value100000000")]
    [DataRow(null, -3, "ValueMinus3")]
    public void FromLabel_BuildsAnIdentifierFromTheWordsOfTheLabel(string? label, int value, string expected)
    {
        Assert.AreEqual(expected, CSharpNames.FromLabel(label, value));
    }

    [TestMethod]
    public void Xml_EscapesMarkupAndJoinsLines()
    {
        Assert.AreEqual("a &lt;b&gt; &amp; c d", CSharpNames.Xml("a <b> & c\r\nd"));
    }

    [TestMethod]
    public void NameScope_SuffixesTakenNamesWithTheFirstFreeNumber()
    {
        var scope = new NameScope("Id", "Name_2");

        Assert.AreEqual("Value", scope.Claim("Value"));
        Assert.AreEqual("Value_2", scope.Claim("Value"));
        Assert.AreEqual("Value_3", scope.Claim("Value"));
        Assert.AreEqual("Id_2", scope.Claim("Id"));
        Assert.AreEqual("Name", scope.Claim("Name"));
        Assert.AreEqual("Name_3", scope.Claim("Name"));
        Assert.AreEqual("value", scope.Claim("value"));
    }
}
