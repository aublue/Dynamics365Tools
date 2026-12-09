// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.I18n;

[TestClass]
public sealed class PlaceholdersTests
{
    [TestMethod]
    [DataRow("", "")]
    [DataRow("No placeholders", "")]
    [DataRow("{name}", "{name}")]
    [DataRow("Hello {name}, {count} {name}", "{count},{name}")]
    [DataRow("{b}{a}{B}{a_1}", "{B},{a},{a_1},{b}")]
    [DataRow("{{name}}", "")]
    [DataRow("{{{name}}}", "{name}")]
    [DataRow("}}{name}", "{name}")]
    [DataRow("{}", "")]
    [DataRow("{ name}", "")]
    [DataRow("{name", "")]
    [DataRow("{na-me}", "")]
    [DataRow("{x{name}", "{name}")]
    [DataRow("a {", "")]
    [DataRow("{Z9}", "{Z9}")]
    [DataRow("{azAZ09_}", "{azAZ09_}")]
    [DataRow("{`}{@}{[}{/}{:}", "")]
    public void Find_ReturnsSortedDistinctNames(string template, string expected)
    {
        Assert.AreEqual(expected, string.Join(",", Placeholders.Find(template).Select(name => "{" + name + "}")));
    }
}
