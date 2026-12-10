// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Mcp.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class NameMatcherTests
{
    [TestMethod]
    [DataRow("name", "name", 0)]
    [DataRow("NAME", "name", 0)]
    [DataRow("nmae", "name", 1)]
    [DataRow("ab", "ba", 1)]
    [DataRow("kitten", "sitting", 3)]
    [DataRow("", "abc", 3)]
    [DataRow("abc", "", 3)]
    [DataRow("revenu", "revenue", 1)]
    [DataRow("ca", "abc", 3)]
    [DataRow("abcd", "acbd", 1)]
    public void Distance_CountsEditsAndNeighbourSwaps(string source, string target, int expected) =>
        Assert.AreEqual(expected, NameMatcher.Distance(source, target));

    [TestMethod]
    public void Suggest_ReturnsClosestNamesBestFirst()
    {
        CollectionAssert.AreEqual(new[] { "name" }, NameMatcher.Suggest("nmae", ["revenue", "name", "fullname"]).ToArray());
        CollectionAssert.AreEqual(new[] { "acme_name", "acme_namx", "acme_named" }, NameMatcher.Suggest("acme_nam", ["acme_names", "acme_named", "acme_namx", "acme_name", "acme_namexx"]).ToArray());
        Assert.AreEqual(0, NameMatcher.Suggest("zzzz", ["name"]).Count);
    }

    [TestMethod]
    public void Suggest_AllowsAThirdOfTheLengthButAtLeastTwoEdits()
    {
        CollectionAssert.AreEqual(new[] { "abcdxy" }, NameMatcher.Suggest("abcdef", ["abcdxy", "abcxyz"]).ToArray());
        CollectionAssert.AreEqual(new[] { "abcdefghwxyz" }, NameMatcher.Suggest("abcdefghijkl", ["abcdefghwxyz", "abcdefgvwxyz"]).ToArray());
        CollectionAssert.AreEqual(new[] { "xy" }, NameMatcher.Suggest("ab", ["xy"]).ToArray());
    }

    [TestMethod]
    [DataRow("account", "Account", 1.0)]
    [DataRow("acc", "account", 0.9)]
    [DataRow("count", "account", 0.8)]
    [DataRow("acount", "account", 0.857)]
    [DataRow("accounts", "account", 0.875)]
    [DataRow("prority", "Business Priority Level", 0.875)]
    [DataRow("prority", "acme_priority", 0.875)]
    [DataRow("latitdue", "address1:latitude", 0.875)]
    [DataRow("kikoff", "pre-kickoff", 0.857)]
    [DataRow("account", "", 0.0)]
    [DataRow("account", null, 0.0)]
    public void Score_RanksEqualPrefixContainedAndSimilar(string term, string? text, double expected) =>
        Assert.AreEqual(expected, NameMatcher.Score(term, text), 0.001);
}
