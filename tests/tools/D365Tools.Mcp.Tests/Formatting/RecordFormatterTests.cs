// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Safeguards;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Tests.Formatting;

[TestClass]
public sealed class RecordFormatterTests
{
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid OtherId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    private static readonly RecordFormatter Formatter = new(AccessPolicy.Default);

    private static string Format(Entity entity, string[]? columns = null, bool formatted = false) =>
        McpJson.Text(Formatter.Format(entity, columns, formatted).Record);

    [TestMethod]
    public void Format_ValueKinds_AreCompact()
    {
        var entity = new Entity("account", Id)
        {
            ["name"] = "Contoso Ltd",
            ["primarycontactid"] = new EntityReference("contact", OtherId) { Name = "Primary Contact" },
            ["ownerid"] = new EntityReference("systemuser", OtherId),
            ["industrycode"] = new OptionSetValue(3),
            ["revenue"] = new Money(12.5m),
            ["createdon"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            ["x_flag"] = true,
            ["x_int"] = 7,
            ["x_long"] = 8L,
            ["x_double"] = 1.25,
            ["x_decimal"] = 2.5m,
            ["x_guid"] = OtherId,
            ["x_bytes"] = new byte[] { 1, 2, 3 },
            ["x_other"] = new Uri("https://example.invalid/"),
            ["x_empty"] = null,
        };
        entity.FormattedValues["industrycode"] = "Consulting";

        Assert.AreEqual(
            "{\"_id\":\"11111111-2222-3333-4444-555555555555\",\"name\":\"Contoso Ltd\","
            + "\"primarycontactid\":{\"id\":\"99999999-8888-7777-6666-555555555555\",\"table\":\"contact\",\"name\":\"Primary Contact\"},"
            + "\"ownerid\":{\"id\":\"99999999-8888-7777-6666-555555555555\",\"table\":\"systemuser\"},"
            + "\"industrycode\":{\"value\":3,\"label\":\"Consulting\"},\"revenue\":12.5,\"createdon\":\"2026-01-02T03:04:05Z\","
            + "\"x_flag\":true,\"x_int\":7,\"x_long\":8,\"x_double\":1.25,\"x_decimal\":2.5,"
            + "\"x_guid\":\"99999999-8888-7777-6666-555555555555\",\"x_bytes\":{\"binaryLength\":3},\"x_other\":\"https://example.invalid/\"}",
            Format(entity, ["name", "primarycontactid", "ownerid", "industrycode", "revenue", "createdon", "x_flag", "x_int", "x_long", "x_double", "x_decimal", "x_guid", "x_bytes", "x_other", "x_empty", "x_missing"]));
    }

    [TestMethod]
    public void Format_LocalDates_AreConvertedToUtc()
    {
        var local = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local);
        var entity = new Entity("account", Id) { ["createdon"] = local };

        var text = Formatter.Format(entity, ["createdon"], false).Record["createdon"]!.GetValue<string>();

        Assert.AreEqual(local.ToUniversalTime(), DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal));
    }

    [TestMethod]
    public void Format_ChoiceWithoutLabel_HasValueOnly()
    {
        Assert.AreEqual("{\"_id\":\"11111111-2222-3333-4444-555555555555\",\"statecode\":{\"value\":0}}", Format(new Entity("account", Id) { ["statecode"] = new OptionSetValue(0) }, ["statecode"]));
    }

    [TestMethod]
    public void Format_MultiSelect_PairsLabelsWhenCountsMatch()
    {
        var entity = new Entity("account", Id)
        {
            ["x_paired"] = new OptionSetValueCollection([new OptionSetValue(1), new OptionSetValue(2)]),
            ["x_unpaired"] = new OptionSetValueCollection([new OptionSetValue(1), new OptionSetValue(2)]),
            ["x_unlabelled"] = new OptionSetValueCollection([new OptionSetValue(4)]),
        };
        entity.FormattedValues["x_paired"] = "Red; Blue";
        entity.FormattedValues["x_unpaired"] = "Red";

        var record = Formatter.Format(entity, ["x_paired", "x_unpaired", "x_unlabelled"], true).Record;

        Assert.AreEqual("[{\"value\":1,\"label\":\"Red\"},{\"value\":2,\"label\":\"Blue\"}]", McpJson.Text(record["x_paired"]!));
        Assert.AreEqual("[{\"value\":1},{\"value\":2}]", McpJson.Text(record["x_unpaired"]!));
        Assert.AreEqual("[{\"value\":4}]", McpJson.Text(record["x_unlabelled"]!));
        Assert.IsNull(record[RecordFormatter.FormattedKey]);
    }

    [TestMethod]
    public void Format_PartyList_BecomesLookups()
    {
        var party = new Entity("activityparty") { ["partyid"] = new EntityReference("contact", OtherId) { Name = "Party" } };
        var entity = new Entity("phonecall", Id) { ["to"] = new EntityCollection([party, new Entity("activityparty")]) };

        Assert.AreEqual("[{\"id\":\"99999999-8888-7777-6666-555555555555\",\"table\":\"contact\",\"name\":\"Party\"}]", McpJson.Text(Formatter.Format(entity, ["to"], false).Record["to"]!));
    }

    [TestMethod]
    public void Format_FormattedValues_OnlyOnRequest_AndNotForInlineLabels()
    {
        var entity = new Entity("account", Id)
        {
            ["revenue"] = new Money(10m),
            ["industrycode"] = new OptionSetValue(1),
            ["ownerid"] = new EntityReference("systemuser", OtherId),
            ["to"] = new EntityCollection(),
            ["x_multi"] = new OptionSetValueCollection([new OptionSetValue(1)]),
        };
        entity.FormattedValues["revenue"] = "$10.00";
        entity.FormattedValues["industrycode"] = "Accounting";
        entity.FormattedValues["ownerid"] = "Owner";
        entity.FormattedValues["to"] = "Party";
        entity.FormattedValues["x_multi"] = "One";
        string[] columns = ["revenue", "industrycode", "ownerid", "to", "x_multi"];

        var without = Formatter.Format(entity, columns, false).Record;
        var with = Formatter.Format(entity, columns, true).Record;

        Assert.IsNull(without[RecordFormatter.FormattedKey]);
        Assert.AreEqual("{\"revenue\":\"$10.00\"}", McpJson.Text(with[RecordFormatter.FormattedKey]!));
    }

    [TestMethod]
    public void Format_NoColumns_TakesReturnedColumnsWithoutPrimaryKey()
    {
        var entity = new Entity("account", Id) { ["accountid"] = Id, ["name"] = "A", ["x_ref"] = OtherId };

        Assert.AreEqual("{\"_id\":\"11111111-2222-3333-4444-555555555555\",\"name\":\"A\",\"x_ref\":\"99999999-8888-7777-6666-555555555555\"}", Format(entity));
    }

    [TestMethod]
    public void Format_EmptyId_IsOmitted()
    {
        Assert.AreEqual("{\"count\":3}", Format(new Entity("account") { ["count"] = new AliasedValue("account", "accountid", 3) }));
    }

    [TestMethod]
    public void Format_AliasedValues_AreUnwrappedAndChecked()
    {
        var entity = new Entity("account", Id)
        {
            ["c.fullname"] = new AliasedValue("contact", "fullname", "Linked Name"),
            ["c.x_password"] = new AliasedValue("contact", "x_password", "hidden"),
            ["c.x_empty"] = new AliasedValue("contact", "x_empty", null),
        };
        entity.FormattedValues["c.fullname"] = "Linked Name";

        Assert.AreEqual("{\"_id\":\"11111111-2222-3333-4444-555555555555\",\"c.fullname\":\"Linked Name\",\"_formatted\":{\"c.fullname\":\"Linked Name\"}}", Format(entity, null, true));
    }

    [TestMethod]
    public void Format_DeniedColumns_NeverAppear()
    {
        var entity = new Entity("account", Id) { ["name"] = "A", ["x_secret"] = "hidden" };
        entity.FormattedValues["x_secret"] = "hidden";

        Assert.AreEqual("{\"_id\":\"11111111-2222-3333-4444-555555555555\",\"name\":\"A\"}", Format(entity, ["name", "x_secret"], true));
    }

    [TestMethod]
    public void Format_LongTexts_AreTruncatedWithMarker()
    {
        var exact = new string('a', RecordFormatter.MaxTextLength);
        var longer = new string('b', RecordFormatter.MaxTextLength + 1);

        var fits = Formatter.Format(new Entity("account", Id) { ["d"] = exact }, ["d"], false);
        var cut = Formatter.Format(new Entity("account", Id) { ["d"] = longer }, ["d"], false);
        var cutLabel = new Entity("account", Id) { ["revenue"] = new Money(1m) };
        cutLabel.FormattedValues["revenue"] = longer;

        Assert.IsFalse(fits.Truncated);
        Assert.AreEqual(exact, fits.Record["d"]!.GetValue<string>());
        Assert.IsTrue(cut.Truncated);
        Assert.AreEqual(new string('b', RecordFormatter.MaxTextLength) + RecordFormatter.TruncationMarker, cut.Record["d"]!.GetValue<string>());
        Assert.IsTrue(Formatter.Format(cutLabel, ["revenue"], true).Truncated);
    }

    [TestMethod]
    public void Constructor_NullPolicy_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordFormatter(null!));
    }

    [TestMethod]
    public void McpJson_KeepsNonAsciiLetters()
    {
        Assert.AreEqual("{\"n\":\"Müller & Söhne\"}", McpJson.Text(new JsonObject { ["n"] = "Müller & Söhne" }));
    }
}
