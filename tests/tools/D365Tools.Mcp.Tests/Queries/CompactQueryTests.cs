// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.Mcp.Queries;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Queries;

[TestClass]
public sealed class CompactQueryTests
{
    private static string Build(string json) => CompactQuery.ToFetchXml(new ToolArguments(Fixtures.Args(json)));

    private static D365Exception Fails(string json) => Assert.ThrowsExactly<D365Exception>(() => Build(json));

    [TestMethod]
    public void ToFetchXml_Minimal_HasTableAndColumns()
    {
        Assert.AreEqual(
            "<fetch><entity name=\"account\"><attribute name=\"name\" /><attribute name=\"revenue\" /></entity></fetch>",
            Build("""{"table":"account","columns":["name","revenue"]}"""));
    }

    [TestMethod]
    public void ToFetchXml_Full_TranslatesOrderFilterAndTop()
    {
        var fetchXml = Build("""
            {"table":"account","columns":["name"],"top":5,"filterType":"or",
             "orderBy":[{"column":"name","descending":true},{"column":"revenue"}],
             "filter":[
               {"column":"statecode","value":0},
               {"column":"name","operator":"like","value":"C%"},
               {"column":"revenue","operator":"ge","value":1.5},
               {"column":"donotemail","operator":"ne","value":true},
               {"column":"donotfax","operator":"eq","value":false},
               {"column":"industrycode","operator":"in","value":[1,"2"]},
               {"column":"parentaccountid","operator":"null"}
             ]}
            """);

        Assert.AreEqual(
            "<fetch count=\"5\"><entity name=\"account\"><attribute name=\"name\" />"
            + "<order attribute=\"name\" descending=\"true\" /><order attribute=\"revenue\" />"
            + "<filter type=\"or\">"
            + "<condition attribute=\"statecode\" operator=\"eq\" value=\"0\" />"
            + "<condition attribute=\"name\" operator=\"like\" value=\"C%\" />"
            + "<condition attribute=\"revenue\" operator=\"ge\" value=\"1.5\" />"
            + "<condition attribute=\"donotemail\" operator=\"ne\" value=\"1\" />"
            + "<condition attribute=\"donotfax\" operator=\"eq\" value=\"0\" />"
            + "<condition attribute=\"industrycode\" operator=\"in\"><value>1</value><value>2</value></condition>"
            + "<condition attribute=\"parentaccountid\" operator=\"null\" />"
            + "</filter></entity></fetch>",
            fetchXml);
    }

    [TestMethod]
    [DataRow("eq", "eq")]
    [DataRow("ne", "ne")]
    [DataRow("gt", "gt")]
    [DataRow("ge", "ge")]
    [DataRow("lt", "lt")]
    [DataRow("le", "le")]
    [DataRow("like", "like")]
    [DataRow("notLike", "not-like")]
    public void ToFetchXml_ScalarOperators_AreMapped(string name, string expected)
    {
        var fetchXml = Build($$"""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"{{name}}","value":"v"}]}""");

        StringAssert.Contains(fetchXml, $"operator=\"{expected}\" value=\"v\"");
        StringAssert.Contains(fetchXml, "<filter type=\"and\">");
    }

    [TestMethod]
    [DataRow("in", "in")]
    [DataRow("notIn", "not-in")]
    public void ToFetchXml_ListOperators_WriteValues(string name, string expected)
    {
        var fetchXml = Build($$"""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"{{name}}","value":["a"]}]}""");

        StringAssert.Contains(fetchXml, $"operator=\"{expected}\"><value>a</value></condition>");
    }

    [TestMethod]
    [DataRow("null", "null")]
    [DataRow("notNull", "not-null")]
    public void ToFetchXml_UnaryOperators_IgnoreValues(string name, string expected)
    {
        var fetchXml = Build($$"""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"{{name}}","value":"ignored"}]}""");

        StringAssert.Contains(fetchXml, $"<condition attribute=\"c\" operator=\"{expected}\" />");
    }

    [TestMethod]
    public void OperatorNames_ListsTheCompactNames()
    {
        CollectionAssert.AreEquivalent(
            new[] { "eq", "ne", "gt", "ge", "lt", "le", "like", "notLike", "in", "notIn", "null", "notNull" },
            CompactQuery.OperatorNames.ToArray());
    }

    [TestMethod]
    public void ToFetchXml_ValuesAreEscaped()
    {
        StringAssert.Contains(Build("""{"table":"t","columns":["c"],"filter":[{"column":"c","value":"a\"<b"}]}"""), "value=\"a&quot;&lt;b\"");
    }

    [TestMethod]
    public void ToFetchXml_UnknownOperator_Throws()
    {
        var exception = Fails("""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"between","value":1}]}""");

        Assert.AreEqual("mcp.query.operatorUnknown", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("operator", out var name));
        Assert.AreEqual("between", name);
    }

    [TestMethod]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c"}]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","value":null}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","value":{}}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"in","value":[]}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"in","value":"a"}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"value":1}]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"t","columns":["c"],"filter":["c"]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"filterType":"xor","filter":[{"column":"c","value":1}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":["c"],"orderBy":[{"descending":true}]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"t","columns":["c"],"orderBy":[{"column":"c","descending":"yes"}]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"t","columns":[]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"t"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"t","columns":["c"],"top":0}""", "mcp.tool.argumentInvalid")]
    public void ToFetchXml_InvalidArguments_Throw(string json, string code)
    {
        Assert.AreEqual(code, Fails(json).ErrorCode);
    }

    [TestMethod]
    public void ToFetchXml_ExplicitAnd_IsAccepted()
    {
        StringAssert.Contains(Build("""{"table":"t","columns":["c"],"filterType":"and","filter":[{"column":"c","value":1}]}"""), "<filter type=\"and\">");
    }

    [TestMethod]
    [DataRow("""{"table":"t","columns":["c"],"filterType":"xor","filter":[{"column":"c","value":1}]}""", "filterType")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c"}]}""", "filter.value")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","operator":"in","value":"a"}]}""", "filter.value")]
    [DataRow("""{"table":"t","columns":["c"],"filter":[{"column":"c","value":{}}]}""", "filter.value")]
    public void ToFetchXml_Errors_NameTheArgument(string json, string argument)
    {
        Assert.IsTrue(Fails(json).Error.Arguments.TryGetValue("argument", out var name));
        Assert.AreEqual(argument, name);
    }

    [TestMethod]
    public void ToFetchXml_EmptyFilter_AddsNoFilterElement()
    {
        Assert.IsFalse(Build("""{"table":"t","columns":["c"],"filter":[],"filterType":"or"}""").Contains("<filter", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ToFetchXml_DuplicateKeys_LastWins()
    {
        StringAssert.Contains(Build("""{"table":"t","columns":["c"],"filter":[{"column":"a","column":"b","value":1}]}"""), "attribute=\"b\"");
    }

    [TestMethod]
    public void ToFetchXml_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CompactQuery.ToFetchXml(null!));
    }
}
