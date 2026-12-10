// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class FetchXmlAndPagingTests
{
    private InMemoryOrganizationService _service = null!;
    private Contact _anna = null!;
    private Account[] _accounts = null!;

    [TestInitialize]
    public void Arrange()
    {
        _service = NewService();
        _anna = new Contact { Id = Guid.NewGuid(), FirstName = "Anna" };
        _accounts = Enumerable.Range(1, 5)
            .Select(index => new Account { Id = Guid.NewGuid(), Name = "A" + index, NumberOfEmployees = index * 10, DoNotEMail = index == 1 })
            .ToArray();
        _accounts[0].PrimaryContactId = _anna.ToEntityReference();
        _service.Seed(_anna);
        _service.Seed(_accounts);
    }

    [TestMethod]
    public void Fetch_AttributesFiltersAndOrders()
    {
        var result = Fetch("""
            <fetch>
              <entity name="account">
                <attribute name="name" />
                <order attribute="numberofemployees" descending="true" />
                <filter type="or">
                  <condition attribute="numberofemployees" operator="ge" value="40" />
                  <condition attribute="name" operator="eq" value="A1" />
                  <filter>
                    <condition attribute="numberofemployees" operator="between"><value>20</value><value>20</value></condition>
                    <condition attribute="donotemail" operator="eq" value="0" />
                  </filter>
                </filter>
              </entity>
            </fetch>
            """);

        CollectionAssert.AreEqual(new[] { "A5", "A4", "A2", "A1" }, Names(result));
        CollectionAssert.AreEquivalent(new[] { Account.Fields.AccountId, Account.Fields.Name }, result.Entities[0].Attributes.Keys.ToArray());
    }

    [TestMethod]
    [DataRow("eq", "value=\"A2\"", new[] { "A2" })]
    [DataRow("ne", "value=\"A2\"", new[] { "A1", "A3", "A4", "A5" })]
    [DataRow("neq", "value=\"A2\"", new[] { "A1", "A3", "A4", "A5" })]
    [DataRow("like", "value=\"%3\"", new[] { "A3" })]
    [DataRow("gt", "value=\"A4\"", new[] { "A5" })]
    [DataRow("lt", "value=\"A2\"", new[] { "A1" })]
    [DataRow("le", "value=\"A2\"", new[] { "A1", "A2" })]
    [DataRow("ge", "value=\"A4\"", new[] { "A4", "A5" })]
    [DataRow("null", "", new string[0])]
    [DataRow("not-null", "", new[] { "A1", "A2", "A3", "A4", "A5" })]
    public void Fetch_Operators(string op, string value, string[] expected)
    {
        var result = Fetch($"""<fetch><entity name="account"><attribute name="name" /><filter><condition attribute="name" operator="{op}" {value} /></filter></entity></fetch>""");

        CollectionAssert.AreEqual(expected, Names(result));
    }

    [TestMethod]
    public void Fetch_InWithValueElements()
    {
        var result = Fetch("""<fetch><entity name="account"><attribute name="name" /><filter><condition attribute="name" operator="in"><value>A2</value><value>A4</value></condition></filter></entity></fetch>""");

        CollectionAssert.AreEqual(new[] { "A2", "A4" }, Names(result));
    }

    [TestMethod]
    public void Fetch_TopAllAttributesAndNoFilter()
    {
        var result = Fetch("""<fetch top="2" distinct="false" mapping="logical"><entity name="account"><all-attributes /></entity></fetch>""");

        Assert.HasCount(2, result.Entities);
        Assert.AreEqual(10, result.Entities[0].ToEntity<Account>().NumberOfEmployees);
        Assert.HasCount(1, _service.Diagnostics.Warnings);
    }

    [TestMethod]
    public void Fetch_LinkEntities_InnerAndOuterWithAliasAndCondition()
    {
        var inner = Fetch("""
            <fetch>
              <entity name="account">
                <attribute name="name" />
                <link-entity name="contact" from="contactid" to="primarycontactid" alias="pc">
                  <attribute name="firstname" />
                  <filter><condition attribute="firstname" operator="eq" value="Anna" /></filter>
                </link-entity>
              </entity>
            </fetch>
            """);
        var outer = Fetch("""
            <fetch>
              <entity name="account">
                <attribute name="name" />
                <link-entity name="contact" from="contactid" to="primarycontactid" link-type="outer" alias="pc" />
                <filter><condition entityname="pc" attribute="contactid" operator="null" /></filter>
              </entity>
            </fetch>
            """);

        Assert.AreEqual("Anna", inner.Entities.Single().GetAttributeValue<AliasedValue>("pc.firstname").Value);
        CollectionAssert.AreEqual(new[] { "A2", "A3", "A4", "A5" }, Names(outer));
    }

    [TestMethod]
    public void Fetch_LinkEntityAllAttributesAndOrderAscending()
    {
        var result = Fetch("""
            <fetch>
              <entity name="account">
                <attribute name="name" />
                <order attribute="name" descending="false" />
                <link-entity name="contact" from="contactid" to="primarycontactid" link-type="inner">
                  <all-attributes />
                </link-entity>
              </entity>
            </fetch>
            """);

        Assert.AreEqual("Anna", result.Entities.Single().GetAttributeValue<AliasedValue>("contact1.firstname").Value);
    }

    [TestMethod]
    [DataRow("""<fetch aggregate="true"><entity name="account" /></fetch>""", "Aggregate FetchXml")]
    [DataRow("""<fetch distinct="true"><entity name="account" /></fetch>""", "Distinct")]
    [DataRow("""<query><entity name="account" /></query>""", "FetchXml element <query>")]
    [DataRow("""<fetch><table name="account" /></fetch>""", "FetchXml element <table>")]
    [DataRow("""<fetch><entity name="account"><attribute name="name" alias="x" /><savedquery /></entity></fetch>""", "FetchXml element <savedquery>")]
    [DataRow("""<fetch><entity name="account"><link-entity name="contact" from="contactid" to="primarycontactid" link-type="exists" /></entity></fetch>""", "Link type 'exists'")]
    [DataRow("""<fetch><entity name="account"><filter><condition attribute="name" operator="begins-with" value="A" /></filter></entity></fetch>""", "FetchXml operator 'begins-with' (supported: eq, ne, neq, null, not-null, in, like, gt, ge, lt, le, between)")]
    [DataRow("""<fetch><entity name="account"><filter><order attribute="name" /></filter></entity></fetch>""", "FetchXml element <order>")]
    [DataRow("""<fetch><entity name="account"><link-entity name="contact" from="contactid" to="primarycontactid"><order attribute="firstname" /></link-entity></entity></fetch>""", "An order on a link entity")]
    [DataRow("""<fetch><entity name="account"><link-entity name="contact" from="contactid" to="primarycontactid"><link-entity name="account" from="primarycontactid" to="contactid" /></link-entity></entity></fetch>""", "A nested link entity")]
    public void Fetch_UnsupportedFeatures(string fetchXml, string feature)
    {
        var exception = Assert.ThrowsExactly<NotSupportedException>(() => Fetch(fetchXml));

        StringAssert.StartsWith(exception.Message, feature + " is not supported by the in-memory query engine. Supported: conditions");
    }

    [TestMethod]
    public void Fetch_MissingRequiredAttribute_ReportsInvalidArgument()
    {
        var fault = Fault(() => Fetch("""<fetch><entity><attribute name="name" /></entity></fetch>"""));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        Assert.AreEqual("FetchXml element <entity> needs the attribute 'name'.", fault.Message);
    }

    [TestMethod]
    public void Fetch_Paging_WithPageNumberAndCookie()
    {
        const string Template = """<fetch count="2" page="{0}" returntotalrecordcount="true" {1}><entity name="account"><attribute name="name" /><order attribute="name" /></entity></fetch>""";

        var first = Fetch(string.Format(System.Globalization.CultureInfo.InvariantCulture, Template, 1, ""));
        var cookie = System.Security.SecurityElement.Escape(first.PagingCookie);
        var second = Fetch(string.Format(System.Globalization.CultureInfo.InvariantCulture, Template, 2, $"paging-cookie=\"{cookie}\""));
        var third = Fetch(string.Format(System.Globalization.CultureInfo.InvariantCulture, Template, 3, ""));

        CollectionAssert.AreEqual(new[] { "A1", "A2" }, Names(first));
        Assert.IsTrue(first.MoreRecords);
        Assert.AreEqual(5, first.TotalRecordCount);
        Assert.AreEqual($"<cookie page=\"1\"><accountid last=\"{_accounts[1].Id.ToString("B").ToUpperInvariant()}\" first=\"{_accounts[0].Id.ToString("B").ToUpperInvariant()}\" /></cookie>", first.PagingCookie);
        CollectionAssert.AreEqual(new[] { "A3", "A4" }, Names(second));
        Assert.IsTrue(second.MoreRecords);
        CollectionAssert.AreEqual(new[] { "A5" }, Names(third));
        Assert.IsFalse(third.MoreRecords);
    }

    [TestMethod]
    public void QueryExpression_Paging_CookieContinuesAfterLastRowEvenWhenRowsChange()
    {
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        query.PageInfo = new PagingInfo { Count = 2, PageNumber = 1 };
        var first = _service.RetrieveMultiple(query);
        _service.Delete(Account.EntityLogicalName, _accounts[0].Id);

        query.PageInfo.PageNumber = 2;
        query.PageInfo.PagingCookie = first.PagingCookie;
        var second = _service.RetrieveMultiple(query);

        CollectionAssert.AreEqual(new[] { "A3", "A4" }, Names(second));
        Assert.AreEqual(-1, second.TotalRecordCount);
        StringAssert.StartsWith(second.PagingCookie, "<cookie page=\"2\">");
    }

    [TestMethod]
    public void Paging_UnknownCookieRow_FallsBackToPageNumber()
    {
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        query.PageInfo = new PagingInfo { Count = 2, PageNumber = 2, PagingCookie = $"<cookie page=\"1\"><accountid last=\"{Guid.NewGuid():B}\" /></cookie>" };
        var noLast = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        noLast.PageInfo = new PagingInfo { Count = 2, PageNumber = 3, PagingCookie = "<cookie page=\"2\"><accountid /></cookie>" };

        CollectionAssert.AreEqual(new[] { "A3", "A4" }, Names(_service.RetrieveMultiple(query)));
        CollectionAssert.AreEqual(new[] { "A5" }, Names(_service.RetrieveMultiple(noLast)));
    }

    [TestMethod]
    public void Paging_PageNumberZero_IsFirstPage_AndEmptyPageHasNoCookie()
    {
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        query.PageInfo = new PagingInfo { Count = 5, PageNumber = 0 };
        var beyond = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        beyond.PageInfo = new PagingInfo { Count = 5, PageNumber = 2 };

        var first = _service.RetrieveMultiple(query);
        var empty = _service.RetrieveMultiple(beyond);

        Assert.HasCount(5, first.Entities);
        Assert.IsFalse(first.MoreRecords);
        StringAssert.StartsWith(first.PagingCookie, "<cookie page=\"1\">");
        Assert.IsEmpty(empty.Entities);
        Assert.IsNull(empty.PagingCookie);
        Assert.IsFalse(empty.MoreRecords);
    }

    [TestMethod]
    public void QueryByAttribute_UsesEqualConditionsOrdersTopAndPaging()
    {
        _service.Seed(new Account { Name = "A1", NumberOfEmployees = 99 });
        var query = new QueryByAttribute(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.NumberOfEmployees) };
        query.AddAttributeValue(Account.Fields.Name, "A1");
        query.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Descending);
        var two = new QueryByAttribute(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name), TopCount = 1 };
        two.AddAttributeValue(Account.Fields.Name, "A1");
        two.AddAttributeValue(Account.Fields.NumberOfEmployees, 10);
        var paged = new QueryByAttribute(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.NumberOfEmployees), PageInfo = new PagingInfo { Count = 1, PageNumber = 2 } };
        paged.AddAttributeValue(Account.Fields.Name, "A1");

        var result = _service.RetrieveMultiple(query);

        CollectionAssert.AreEqual(new int?[] { 99, 10 }, result.Entities.Select(row => row.ToEntity<Account>().NumberOfEmployees).ToArray());
        Assert.AreEqual(_accounts[0].Id, _service.RetrieveMultiple(two).Entities.Single().Id);
        Assert.AreEqual(99, _service.RetrieveMultiple(paged).Entities.Single().ToEntity<Account>().NumberOfEmployees);
    }

    private EntityCollection Fetch(string fetchXml)
    {
        return _service.RetrieveMultiple(new FetchExpression(fetchXml));
    }

    private static string[] Names(EntityCollection result)
    {
        return result.Entities.Select(row => row.ToEntity<Account>().Name).ToArray();
    }
}
