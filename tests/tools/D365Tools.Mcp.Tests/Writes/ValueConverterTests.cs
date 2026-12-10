// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Tests.Writes;

[TestClass]
public sealed class ValueConverterTests
{
    private const string Id = "00000000-0000-0000-0000-000000000042";

    private static object? Convert(string type, string json, ColumnInfo? column = null) =>
        ValueConverter.Convert(column ?? new ColumnInfo { Name = "c", Type = type }, JsonElement.Parse(json), AccessPolicy.Default);

    private static string Fails(string type, string json, ColumnInfo? column = null) =>
        Assert.ThrowsExactly<D365Exception>(() => Convert(type, json, column)).Error.ErrorCode;

    [TestMethod]
    public void Scalars_AreConverted()
    {
        Assert.AreEqual("Contoso", Convert("string", "\"Contoso\""));
        Assert.AreEqual("Long text", Convert("memo", "\"Long text\""));
        Assert.AreEqual(42, Convert("integer", "42"));
        Assert.AreEqual(5_000_000_000L, Convert("bigInt", "5000000000"));
        Assert.AreEqual(1.25m, Convert("decimal", "1.25"));
        Assert.AreEqual(new Money(9.5m), Convert("money", "9.5"));
        Assert.AreEqual(0.5d, Convert("double", "0.5"));
        Assert.AreEqual(true, Convert("boolean", "true"));
        Assert.AreEqual(false, Convert("boolean", "false"));
        Assert.AreEqual(Guid.Parse(Id), Convert("uniqueIdentifier", $"\"{Id}\""));
    }

    [TestMethod]
    public void Dates_AreUtc()
    {
        var withOffset = (DateTime)Convert("dateTime", "\"2026-03-01T10:00:00+02:00\"")!;
        var plain = (DateTime)Convert("dateTime", "\"2026-03-01T10:00:00\"")!;

        Assert.AreEqual(new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), withOffset);
        Assert.AreEqual(DateTimeKind.Utc, withOffset.Kind);
        Assert.AreEqual(new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc), plain);
    }

    [TestMethod]
    public void Null_ClearsAnyWritableColumn()
    {
        Assert.IsNull(Convert("string", "null"));
        Assert.IsNull(Convert("lookup", "null"));
    }

    [TestMethod]
    [DataRow("string", "1")]
    [DataRow("memo", "true")]
    [DataRow("integer", "\"1\"")]
    [DataRow("integer", "1.5")]
    [DataRow("integer", "5000000000")]
    [DataRow("bigInt", "\"1\"")]
    [DataRow("bigInt", "1.5")]
    [DataRow("decimal", "\"1\"")]
    [DataRow("money", "\"1\"")]
    [DataRow("double", "\"1\"")]
    [DataRow("boolean", "1")]
    [DataRow("boolean", "\"true\"")]
    [DataRow("dateTime", "\"tomorrow\"")]
    [DataRow("dateTime", "20260101")]
    [DataRow("uniqueIdentifier", "\"x\"")]
    [DataRow("uniqueIdentifier", "1")]
    [DataRow("picklist", "\"1\"")]
    [DataRow("picklist", "1.5")]
    [DataRow("multiSelect", "1")]
    [DataRow("multiSelect", "[1, \"2\"]")]
    public void WrongJsonKinds_AreTypeMismatches(string type, string json)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Convert(type, json)).Error;

        Assert.AreEqual("mcp.query.valueTypeMismatch", error.ErrorCode);
        Assert.IsTrue(error.Arguments.TryGetValue("column", out var column));
        Assert.AreEqual("c", column);
        Assert.IsTrue(error.Arguments.TryGetValue("type", out var type2));
        Assert.AreEqual(type, type2);
    }

    [TestMethod]
    [DataRow("image")]
    [DataRow("file")]
    [DataRow("partyList")]
    [DataRow("virtual")]
    public void OtherTypes_AreNotWritable_EvenWithNull(string type)
    {
        Assert.AreEqual("mcp.write.typeNotWritable", Fails(type, "null"));
        Assert.AreEqual("mcp.write.typeNotWritable", Fails(type, "\"x\""));
    }

    [TestMethod]
    [DataRow("picklist")]
    [DataRow("state")]
    [DataRow("status")]
    public void Choices_MustBeKnownOptions(string type)
    {
        var column = new ColumnInfo { Name = "c", Type = type, Options = [new ChoiceOption(1, "A"), new ChoiceOption(2, "B")] };

        Assert.AreEqual(new OptionSetValue(2), Convert(type, "2", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, "3", column));
        Assert.AreEqual(new OptionSetValue(7), Convert(type, "7"));
    }

    [TestMethod]
    public void MultiSelect_IsACollection()
    {
        var column = new ColumnInfo { Name = "c", Type = "multiSelect", Options = [new ChoiceOption(1, "A"), new ChoiceOption(2, "B")] };

        var value = (OptionSetValueCollection)Convert("multiSelect", "[2, 1]", column)!;

        CollectionAssert.AreEqual(new[] { 2, 1 }, value.Select(option => option.Value).ToArray());
        Assert.AreEqual(0, ((OptionSetValueCollection)Convert("multiSelect", "[]", column)!).Count);
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails("multiSelect", "[1, 3]", column));
    }

    [TestMethod]
    [DataRow("lookup")]
    [DataRow("customer")]
    [DataRow("owner")]
    public void Lookups_NeedAnAllowedTargetAndAnId(string type)
    {
        var column = new ColumnInfo { Name = "c", Type = type, Targets = ["account", "contact"] };

        Assert.AreEqual(new EntityReference("contact", Guid.Parse(Id)), Convert(type, $$"""{"table":"Contact","id":"{{Id}}"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, $$"""{"table":"team","id":"{{Id}}"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, $$"""{"id":"{{Id}}"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, """{"table":"contact","id":"x"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, $$"""{"table":"contact"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, $$"""{"table":1,"id":"{{Id}}"}""", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, $"\"{Id}\"", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails(type, "[]", column));
    }

    [TestMethod]
    public void Lookup_SingleTarget_AcceptsTheIdAlone()
    {
        var column = new ColumnInfo { Name = "primarycontactid", Type = "lookup", Targets = ["contact"] };

        Assert.AreEqual(new EntityReference("contact", Guid.Parse(Id)), Convert("lookup", $"\"{Id}\"", column));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails("lookup", "\"x\"", column));
    }

    [TestMethod]
    public void Lookup_UnknownTargets_AcceptAnyAllowedTable()
    {
        Assert.AreEqual(new EntityReference("team", Guid.Parse(Id)), Convert("lookup", $$"""{"table":"team","id":"{{Id}}"}"""));
        Assert.AreEqual("mcp.query.valueTypeMismatch", Fails("lookup", $"\"{Id}\""));
    }

    [TestMethod]
    public void Lookup_DeniedTarget_IsBlocked()
    {
        var column = new ColumnInfo { Name = "regardingobjectid", Type = "lookup", Targets = ["email", "account"] };

        Assert.AreEqual("mcp.access.tableDenied", Fails("lookup", $$"""{"table":"email","id":"{{Id}}"}""", column));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        var value = JsonElement.Parse("1");

        Assert.ThrowsExactly<ArgumentNullException>(() => ValueConverter.Convert(null!, value, AccessPolicy.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => ValueConverter.Convert(new ColumnInfo { Name = "c", Type = "integer" }, value, null!));
    }
}
