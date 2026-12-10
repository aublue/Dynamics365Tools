// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Mcp.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class ColumnTypesTests
{
    [TestMethod]
    [DataRow("string", "Text")]
    [DataRow("memo", "Text")]
    [DataRow("integer", "Integer")]
    [DataRow("bigInt", "Integer")]
    [DataRow("picklist", "Integer")]
    [DataRow("state", "Integer")]
    [DataRow("status", "Integer")]
    [DataRow("decimal", "Number")]
    [DataRow("double", "Number")]
    [DataRow("money", "Number")]
    [DataRow("boolean", "Boolean")]
    [DataRow("dateTime", "DateTime")]
    [DataRow("lookup", "Guid")]
    [DataRow("customer", "Guid")]
    [DataRow("owner", "Guid")]
    [DataRow("uniqueIdentifier", "Guid")]
    [DataRow("multiSelect", "MultiSelect")]
    [DataRow("image", "Unfilterable")]
    [DataRow("file", "Unfilterable")]
    [DataRow("partyList", "Any")]
    [DataRow("String", "Any")]
    public void KindOf_MapsTypeNames(string type, string expected) => Assert.AreEqual(Enum.Parse<ValueKind>(expected), ColumnTypes.KindOf(type));

    [TestMethod]
    [DataRow("like", "Text", true)]
    [DataRow("like", "Any", true)]
    [DataRow("like", "Integer", false)]
    [DataRow("not-like", "Guid", false)]
    [DataRow("begins-with", "Number", false)]
    [DataRow("not-begin-with", "Boolean", false)]
    [DataRow("ends-with", "DateTime", false)]
    [DataRow("not-end-with", "MultiSelect", false)]
    [DataRow("contain-values", "MultiSelect", true)]
    [DataRow("contain-values", "Any", true)]
    [DataRow("not-contain-values", "Integer", false)]
    [DataRow("contain-values", "Text", false)]
    [DataRow("gt", "Integer", true)]
    [DataRow("ge", "DateTime", true)]
    [DataRow("lt", "Text", true)]
    [DataRow("le", "Boolean", false)]
    [DataRow("gt", "Guid", false)]
    [DataRow("ge", "Guid", false)]
    [DataRow("le", "MultiSelect", false)]
    [DataRow("lt", "MultiSelect", false)]
    [DataRow("eq", "Boolean", true)]
    [DataRow("eq", "Guid", true)]
    [DataRow("null", "Unfilterable", false)]
    [DataRow("last-x-days", "DateTime", true)]
    public void OperatorFits_KnowsWhichOperatorsSuitWhichTypes(string fetchOperator, string kind, bool expected) =>
        Assert.AreEqual(expected, ColumnTypes.OperatorFits(fetchOperator, Enum.Parse<ValueKind>(kind)));

    [TestMethod]
    [DataRow("eq", true)]
    [DataRow("ne", true)]
    [DataRow("gt", true)]
    [DataRow("ge", true)]
    [DataRow("lt", true)]
    [DataRow("le", true)]
    [DataRow("in", true)]
    [DataRow("not-in", true)]
    [DataRow("like", false)]
    [DataRow("null", false)]
    [DataRow("last-x-days", false)]
    public void ChecksValues_OnlyForComparisonsAndLists(string fetchOperator, bool expected) =>
        Assert.AreEqual(expected, ColumnTypes.ChecksValues(fetchOperator));

    [TestMethod]
    [DataRow("42", "Integer", true)]
    [DataRow("-42", "Integer", true)]
    [DataRow("4.2", "Integer", false)]
    [DataRow("abc", "Integer", false)]
    [DataRow("4.2", "Number", true)]
    [DataRow("1e3", "Number", true)]
    [DataRow("4,2", "Number", false)]
    [DataRow("1", "Boolean", true)]
    [DataRow("0", "Boolean", true)]
    [DataRow("TRUE", "Boolean", true)]
    [DataRow("false", "Boolean", true)]
    [DataRow("yes", "Boolean", false)]
    [DataRow("2026-01-31", "DateTime", true)]
    [DataRow("2026-01-31T10:00:00Z", "DateTime", true)]
    [DataRow("yesterday", "DateTime", false)]
    [DataRow("00000000-0000-0000-0000-000000000001", "Guid", true)]
    [DataRow("contoso", "Guid", false)]
    [DataRow("anything", "Text", true)]
    [DataRow("anything", "MultiSelect", true)]
    [DataRow("anything", "Any", true)]
    public void ValueFits_ParsesTheColumnType(string value, string kind, bool expected) =>
        Assert.AreEqual(expected, ColumnTypes.ValueFits(value, Enum.Parse<ValueKind>(kind)));
}
