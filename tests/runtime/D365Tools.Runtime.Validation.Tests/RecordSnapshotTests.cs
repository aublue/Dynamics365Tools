// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Validation.Tests;

[TestClass]
public sealed class RecordSnapshotTests
{
    [TestMethod]
    public void ToJson_EmptyRow_IsAnEmptyObject()
    {
        Assert.AreEqual("{}", RecordSnapshot.ToJson(new Account()));
    }

    [TestMethod]
    public void ToJson_RejectsNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => RecordSnapshot.ToJson(null!));
    }

    [TestMethod]
    public void ToJson_EarlyBoundRow_WritesColumnsInOrdinalOrder()
    {
        var owner = new Guid("0F8FAD5B-D9CB-469F-A165-70867728950E");
        var account = new Account
        {
            Name = "Contoso",
            Revenue = new Money(1234.5m),
            NumberOfEmployees = 12,
            DoNotEMail = true,
            PrimaryContactId = new EntityReference(Contact.EntityLogicalName, owner),
        };

        Assert.AreEqual(
            "{\"donotemail\":true,\"name\":\"Contoso\",\"numberofemployees\":12," +
            "\"primarycontactid\":{\"id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"logicalName\":\"contact\"},\"revenue\":1234.5}",
            RecordSnapshot.ToJson(account));
    }

    [TestMethod]
    [DataRow("text", "\"text\"")]
    [DataRow("quote \" and \\ backslash", "\"quote \\\" and \\\\ backslash\"")]
    [DataRow("tab\tnew\nline\u0001", "\"tab\\u0009new\\u000aline\\u0001\"")]
    [DataRow("umlaut ä and \u2028", "\"umlaut ä and \u2028\"")]
    [DataRow(" ", "\" \"")]
    [DataRow(false, "false")]
    [DataRow(true, "true")]
    [DataRow(42, "42")]
    [DataRow(9007199254740993L, "9007199254740993")]
    [DataRow(1.25d, "1.25")]
    [DataRow(1e21d, "1E+21")]
    [DataRow(double.NaN, "null")]
    [DataRow(double.PositiveInfinity, "null")]
    [DataRow(double.NegativeInfinity, "null")]
    public void ToJson_Scalars(object value, string json)
    {
        Assert.AreEqual("{\"c\":" + json + "}", RecordSnapshot.ToJson(Row(value)));
    }

    [TestMethod]
    public void ToJson_DecimalAndMoney_UseTheInvariantCulture()
    {
        Assert.AreEqual("{\"c\":-0.125}", RecordSnapshot.ToJson(Row(-0.125m)));
        Assert.AreEqual("{\"c\":1000000.01}", RecordSnapshot.ToJson(Row(new Money(1000000.01m))));
    }

    [TestMethod]
    public void ToJson_Choices_AreNumbers()
    {
        Assert.AreEqual("{\"c\":3}", RecordSnapshot.ToJson(Row(new OptionSetValue(3))));
        Assert.AreEqual(
            "{\"c\":[1,20]}",
            RecordSnapshot.ToJson(Row(new OptionSetValueCollection { new OptionSetValue(1), new OptionSetValue(20) })));
        Assert.AreEqual("{\"c\":[]}", RecordSnapshot.ToJson(Row(new OptionSetValueCollection())));
    }

    [TestMethod]
    public void ToJson_IdsAndReferences_AreLowerCaseWithoutBraces()
    {
        var id = new Guid("A1B2C3D4-0000-0000-0000-00000000000F");

        Assert.AreEqual("{\"c\":\"a1b2c3d4-0000-0000-0000-00000000000f\"}", RecordSnapshot.ToJson(Row(id)));
        Assert.AreEqual(
            "{\"c\":{\"id\":\"a1b2c3d4-0000-0000-0000-00000000000f\",\"logicalName\":null}}",
            RecordSnapshot.ToJson(Row(new EntityReference { Id = id })));
    }

    [TestMethod]
    public void ToJson_Dates_AreUtcIsoTexts()
    {
        var utc = new DateTime(2024, 5, 1, 8, 30, 15, 123, DateTimeKind.Utc);

        Assert.AreEqual("{\"c\":\"2024-05-01T08:30:15.123Z\"}", RecordSnapshot.ToJson(Row(utc)));
        Assert.AreEqual(
            "{\"c\":\"2024-05-01T08:30:15.123Z\"}",
            RecordSnapshot.ToJson(Row(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified))));
        Assert.AreEqual("{\"c\":\"2024-05-01T08:30:15.123Z\"}", RecordSnapshot.ToJson(Row(utc.ToLocalTime())));
    }

    [TestMethod]
    public void ToJson_NullValues_AreNull()
    {
        var row = new Entity("t");
        row.Attributes["a"] = null;
        row.Attributes["b"] = new EntityReference("x", Guid.Empty) { LogicalName = null };

        Assert.AreEqual(
            "{\"a\":null,\"b\":{\"id\":\"00000000-0000-0000-0000-000000000000\",\"logicalName\":null}}",
            RecordSnapshot.ToJson(row));
    }

    [TestMethod]
    public void ToJson_UnsupportedTypes_AreLeftOut()
    {
        var row = new Entity("t");
        row.Attributes["a"] = new byte[] { 1 };
        row.Attributes["b"] = new EntityCollection();
        row.Attributes["c"] = 1.5f;
        row.Attributes["d"] = "kept";

        Assert.AreEqual("{\"d\":\"kept\"}", RecordSnapshot.ToJson(row));
    }

    private static Entity Row(object value)
    {
        var row = new Entity("t");
        row.Attributes["c"] = value;
        return row;
    }
}
