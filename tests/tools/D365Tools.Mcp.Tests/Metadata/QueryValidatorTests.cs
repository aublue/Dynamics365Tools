// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Xml.Linq;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class QueryValidatorTests
{
    private static readonly MetadataIndex Index = new SnapshotMetadataSource(Fixtures.SnapshotFolder)
        .LoadIndexAsync(Substitute.For<IDataverseReader>(), null, CancellationToken.None).GetAwaiter().GetResult().Index;

    private static QueryValidator Validator(AccessPolicy? access = null) => new(Index, access ?? AccessPolicy.Default);

    private static D365Error Fails(string fetchXml, AccessPolicy? access = null) =>
        Assert.ThrowsExactly<D365Exception>(() => Validator(access).Validate(XElement.Parse(fetchXml))).Error;

    private static string? Argument(D365Error error, string name) => error.Arguments.TryGetValue(name, out var value) ? (string?)value : null;

    [TestMethod]
    public void Validate_KnownNamesAndFittingFilters_Pass()
    {
        const string fetch = """
            <fetch>
              <entity name="Account">
                <attribute name="name" />
                <attribute name="revenue" aggregate="sum" alias="total" />
                <order attribute="name" />
                <order alias="total" descending="true" />
                <filter>
                  <condition attribute="statecode" operator="eq" value="0" />
                  <condition attribute="statuscode" operator="in"><value>1</value><value>2</value></condition>
                  <condition attribute="name" operator="like" value="C%" />
                  <condition attribute="createdon" operator="last-x-days" value="7" />
                  <condition attribute="primarycontactid" operator="not-null" />
                  <condition attribute="description" />
                  <condition operator="eq" value="x" />
                  <condition entityname="pc" attribute="fullname" operator="begins-with" value="A" />
                </filter>
                <link-entity name="contact" from="contactid" to="primarycontactid" alias="pc">
                  <attribute name="fullname" />
                </link-entity>
              </entity>
            </fetch>
            """;

        Validator().Validate(XElement.Parse(fetch));
    }

    [TestMethod]
    public void Validate_UnknownTable_SuggestsAllowedTables()
    {
        var error = Fails("""<fetch><entity name="acount"><attribute name="name" /></entity></fetch>""");

        Assert.AreEqual("mcp.metadata.tableUnknownSuggest", error.ErrorCode);
        Assert.AreEqual("acount", Argument(error, "table"));
        Assert.AreEqual("account", Argument(error, QueryValidator.SuggestionsArgument));
        var denied = Fails("""<fetch><entity name="acount"><attribute name="name" /></entity></fetch>""", new AccessPolicy([], ["account"], []));
        Assert.AreEqual("mcp.metadata.tableUnknown", denied.ErrorCode);
        Assert.IsNull(Argument(denied, QueryValidator.SuggestionsArgument));
        Assert.AreEqual("mcp.metadata.tableUnknown", Fails("""<fetch><entity name="zzz"><attribute name="name" /></entity></fetch>""").ErrorCode);
    }

    [TestMethod]
    public void Validate_UnknownColumn_SuggestsAllowedColumnsOfThatTable()
    {
        var error = Fails("""<fetch><entity name="account"><attribute name="nmae" /></entity></fetch>""");

        Assert.AreEqual("mcp.metadata.columnUnknownSuggest", error.ErrorCode);
        Assert.AreEqual(("account", "nmae", "name"), (Argument(error, "table"), Argument(error, "column"), Argument(error, QueryValidator.SuggestionsArgument)));
        var denied = Fails("""<fetch><entity name="account"><attribute name="nmae" /></entity></fetch>""", new AccessPolicy([], [], ["account.name"]));
        Assert.AreEqual("mcp.metadata.columnUnknown", denied.ErrorCode);
        Assert.AreEqual(("account", "nmae"), (Argument(denied, "table"), Argument(denied, "column")));
    }

    [TestMethod]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><link-entity name="contact" from="contactidd" to="primarycontactid" /></entity></fetch>""", "contact", "contactidd")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><link-entity name="contact" from="contactid" to="primarycontact" /></entity></fetch>""", "account", "primarycontact")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><link-entity name="contact" from="contactid" to="primarycontactid"><attribute name="name" /></link-entity></entity></fetch>""", "contact", "name")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><order attribute="revenu" /></entity></fetch>""", "account", "revenu")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><filter><condition attribute="nmae" operator="null" /></filter></entity></fetch>""", "account", "nmae")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><filter><condition entityname="pc" attribute="fulname" operator="null" /></filter><link-entity name="contact" from="contactid" to="primarycontactid" alias="pc" /></entity></fetch>""", "contact", "fulname")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" /><link-entity name="contact" from="contactid" to="primarycontactid"><filter><condition attribute="nmae" operator="null" /></filter></link-entity></entity></fetch>""", "contact", "nmae")]
    public void Validate_ChecksColumnsWhereverTheyAreNamed(string fetch, string table, string column)
    {
        var error = Fails(fetch);

        StringAssert.StartsWith(error.ErrorCode, "mcp.metadata.columnUnknown");
        Assert.AreEqual((table, column), (Argument(error, "table"), Argument(error, "column")));
    }

    [TestMethod]
    public void Validate_UnknownLinkTable_Fails() =>
        Assert.AreEqual(
            "contactt",
            Argument(Fails("""<fetch><entity name="account"><attribute name="name" /><link-entity name="contactt" from="contactid" to="primarycontactid" /></entity></fetch>"""), "table"));

    [TestMethod]
    public void Validate_OperatorThatDoesNotFitTheType_Fails()
    {
        var error = Fails("""<fetch><entity name="account"><attribute name="name" /><filter><condition attribute="revenue" operator="like" value="1%" /></filter></entity></fetch>""");

        Assert.AreEqual("mcp.query.operatorTypeMismatch", error.ErrorCode);
        Assert.AreEqual(("like", "revenue", "money"), (Argument(error, "operator"), Argument(error, "column"), Argument(error, "type")));
    }

    [TestMethod]
    [DataRow("""<condition attribute="revenue" operator="eq" value="lots" />""", "revenue", "money")]
    [DataRow("""<condition attribute="statecode" operator="in"><value>0</value><value>active</value></condition>""", "statecode", "state")]
    [DataRow("""<condition attribute="primarycontactid" operator="ne" value="contoso" />""", "primarycontactid", "lookup")]
    public void Validate_ValueThatDoesNotFitTheType_Fails(string condition, string column, string type)
    {
        var error = Fails($"""<fetch><entity name="account"><attribute name="name" /><filter>{condition}</filter></entity></fetch>""");

        Assert.AreEqual("mcp.query.valueTypeMismatch", error.ErrorCode);
        Assert.AreEqual((column, type), (Argument(error, "column"), Argument(error, "type")));
    }

    [TestMethod]
    public void Suggestions_AreJoinedWithCommas()
    {
        var table = new TableInfo { Name = "acme_a", Columns = [new ColumnInfo { Name = "name1", Type = "string" }, new ColumnInfo { Name = "name2", Type = "string" }] };
        var validator = new QueryValidator(new MetadataIndex([table, new TableInfo { Name = "acme_b" }], null), AccessPolicy.Default);

        var tableError = Assert.ThrowsExactly<D365Exception>(() => validator.Table("acme_c")).Error;
        var columnError = Assert.ThrowsExactly<D365Exception>(() => validator.Column(table, "name3")).Error;

        Assert.AreEqual("acme_a, acme_b", Argument(tableError, QueryValidator.SuggestionsArgument));
        Assert.AreEqual("name1, name2", Argument(columnError, QueryValidator.SuggestionsArgument));
    }

    [TestMethod]
    public void TableAndColumn_IgnoreCase()
    {
        var validator = Validator();

        var table = validator.Table("ACCOUNT");

        Assert.AreEqual("account", table.Name);
        Assert.AreEqual("name", validator.Column(table, "Name").Name);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new QueryValidator(null!, AccessPolicy.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => new QueryValidator(Index, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Validator().Validate(null!));
    }
}
