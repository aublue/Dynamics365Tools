// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Xml.Linq;
using D365Tools.Mcp.Queries;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Queries;

[TestClass]
public sealed class FetchQueryTests
{
    private const string Simple = "<fetch><entity name='account'><attribute name='name'/></entity></fetch>";

    private static string ErrorOf(string fetchXml, AccessPolicy? policy = null) =>
        Assert.ThrowsExactly<D365Exception>(() => FetchQuery.Parse(fetchXml, policy ?? AccessPolicy.Default)).ErrorCode;

    [TestMethod]
    public void Parse_Valid_ReturnsRootTable()
    {
        var query = FetchQuery.Parse(Simple, AccessPolicy.Default);

        Assert.AreEqual("account", query.Table);
        Assert.IsFalse(query.HasTop);
    }

    [TestMethod]
    [DataRow("<fetch>")]
    [DataRow("<query><entity name='account'><attribute name='name'/></entity></query>")]
    [DataRow("<fetch/>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/></entity><entity name='contact'/></fetch>")]
    [DataRow("<fetch><entity><attribute name='name'/></entity></fetch>")]
    [DataRow("<fetch><entity name=' '><attribute name='name'/></entity></fetch>")]
    [DataRow("<fetch><attribute name='name'/><entity name='account'><attribute name='name'/></entity></fetch>")]
    [DataRow("<fetch top='0'><entity name='account'><attribute name='name'/></entity></fetch>")]
    [DataRow("<fetch top='x'><entity name='account'><attribute name='name'/></entity></fetch>")]
    public void Parse_Invalid_Throws(string fetchXml)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => FetchQuery.Parse(fetchXml, AccessPolicy.Default).Render(50, null)).ErrorCode;

        Assert.AreEqual("mcp.query.fetchXmlInvalid", error);
    }

    [TestMethod]
    public void Parse_Dtd_IsRejected()
    {
        const string withDtd = "<!DOCTYPE fetch [<!ENTITY x 'account'>]><fetch><entity name='&x;'><attribute name='name'/></entity></fetch>";

        Assert.AreEqual("mcp.query.fetchXmlInvalid", ErrorOf(withDtd));
    }

    [TestMethod]
    public void Parse_AllAttributes_IsRejected()
    {
        Assert.AreEqual("mcp.query.allColumnsNotAllowed", ErrorOf("<fetch><entity name='account'><all-attributes/></entity></fetch>"));
    }

    [TestMethod]
    public void Parse_NoRootColumn_IsRejected()
    {
        const string onlyLinked = "<fetch><entity name='account'><link-entity name='contact' from='parentcustomerid' to='accountid'><attribute name='fullname'/></link-entity></entity></fetch>";

        Assert.AreEqual("mcp.query.columnsRequired", ErrorOf("<fetch><entity name='account'/></fetch>"));
        Assert.AreEqual("mcp.query.columnsRequired", ErrorOf(onlyLinked));
    }

    [TestMethod]
    [DataRow("<fetch><entity name='email'><attribute name='subject'/></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><link-entity name='annotation' from='objectid' to='accountid'/></entity></fetch>")]
    public void Parse_DeniedTable_IsRejected(string fetchXml)
    {
        Assert.AreEqual("mcp.access.tableDenied", ErrorOf(fetchXml));
    }

    [TestMethod]
    [DataRow("<fetch><entity name='account'><attribute name='x_password'/></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><order attribute='x_password'/></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><filter><condition attribute='x_token' operator='not-null'/></filter></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><link-entity name='contact' from='x_secret' to='accountid'/></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><link-entity name='contact' from='parentcustomerid' to='x_secret'/></entity></fetch>")]
    [DataRow("<fetch><entity name='account'><attribute name='name'/><link-entity name='contact' from='parentcustomerid' to='accountid'><attribute name='x_secret'/></link-entity></entity></fetch>")]
    public void Parse_DeniedColumn_IsRejected(string fetchXml)
    {
        Assert.AreEqual("mcp.access.columnDenied", ErrorOf(fetchXml));
    }

    [TestMethod]
    public void Parse_ColumnContext_IsTheEnclosingTable()
    {
        var policy = new AccessPolicy([], [], ["contact.fullname", "account.name"]);
        const string linkedFullName = "<fetch><entity name='account'><attribute name='accountid'/><link-entity name='contact' from='parentcustomerid' to='accountid'><attribute name='fullname'/></link-entity></entity></fetch>";
        const string rootFullName = "<fetch><entity name='account'><attribute name='fullname'/></entity></fetch>";
        const string linkedName = "<fetch><entity name='account'><attribute name='accountid'/><link-entity name='contact' from='parentcustomerid' to='accountid'><attribute name='name'/></link-entity></entity></fetch>";

        Assert.AreEqual("mcp.access.columnDenied", ErrorOf(linkedFullName, policy));
        Assert.AreEqual("account", FetchQuery.Parse(rootFullName, policy).Table);
        Assert.AreEqual("account", FetchQuery.Parse(linkedName, policy).Table);
    }

    [TestMethod]
    public void Parse_ConditionWithEntityName_UsesTheAliasedTable()
    {
        var policy = new AccessPolicy([], [], ["contact.fullname"]);
        const string aliased = "<fetch><entity name='account'><attribute name='name'/><link-entity name='contact' alias='c' from='parentcustomerid' to='accountid'/><filter><condition entityname='C' attribute='fullname' operator='not-null'/></filter></entity></fetch>";
        const string unknownAlias = "<fetch><entity name='account'><attribute name='name'/><filter><condition entityname='z' attribute='fullname' operator='not-null'/></filter></entity></fetch>";

        Assert.AreEqual("mcp.access.columnDenied", ErrorOf(aliased, policy));
        Assert.AreEqual("account", FetchQuery.Parse(unknownAlias, policy).Table);
    }

    [TestMethod]
    public void Parse_OrderWithoutAttribute_IsAccepted()
    {
        const string aggregateOrder = "<fetch aggregate='true'><entity name='account'><attribute name='name' alias='n' groupby='true'/><order alias='n'/></entity></fetch>";

        Assert.AreEqual("account", FetchQuery.Parse(aggregateOrder, AccessPolicy.Default).Table);
    }

    [TestMethod]
    public void Render_FirstPage_SetsCountAndPage()
    {
        var (fetchXml, pageSize) = FetchQuery.Parse(Simple, AccessPolicy.Default).Render(50, null);
        var fetch = XElement.Parse(fetchXml);

        Assert.AreEqual(50, pageSize);
        Assert.AreEqual("50", fetch.Attribute("count")!.Value);
        Assert.AreEqual("1", fetch.Attribute("page")!.Value);
        Assert.IsNull(fetch.Attribute("paging-cookie"));
        Assert.IsNull(fetch.Attribute("top"));
    }

    [TestMethod]
    public void Render_Cursor_SetsPageCookieAndCursorPageSize()
    {
        const string withPaging = "<fetch count='7' page='9' paging-cookie='old'><entity name='account'><attribute name='name'/></entity></fetch>";

        var (fetchXml, pageSize) = FetchQuery.Parse(withPaging, AccessPolicy.Default).Render(50, new PagingCursor(3, "<cookie/>", 2, 20));
        var fetch = XElement.Parse(fetchXml);

        Assert.AreEqual(20, pageSize);
        Assert.AreEqual("20", fetch.Attribute("count")!.Value);
        Assert.AreEqual("3", fetch.Attribute("page")!.Value);
        Assert.AreEqual("<cookie/>", fetch.Attribute("paging-cookie")!.Value);
    }

    [TestMethod]
    [DataRow(10, 50, 10)]
    [DataRow(80, 50, 50)]
    [DataRow(50, 50, 50)]
    public void Render_Count_IsCappedByTheRowLimit(int count, int rowLimit, int expected)
    {
        var fetchXml = $"<fetch count='{count}'><entity name='account'><attribute name='name'/></entity></fetch>";

        var (rendered, pageSize) = FetchQuery.Parse(fetchXml, AccessPolicy.Default).Render(rowLimit, null);

        Assert.AreEqual(expected, pageSize);
        Assert.AreEqual(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), XElement.Parse(rendered).Attribute("count")!.Value);
    }

    [TestMethod]
    [DataRow(10, 50, 10)]
    [DataRow(80, 50, 50)]
    public void Render_Top_IsCappedAndDisablesPaging(int top, int rowLimit, int expected)
    {
        var fetchXml = $"<fetch top='{top}' count='5' page='2'><entity name='account'><attribute name='name'/></entity></fetch>";
        var query = FetchQuery.Parse(fetchXml, AccessPolicy.Default);

        var (rendered, pageSize) = query.Render(rowLimit, new PagingCursor(4, "c", 0, 5));
        var fetch = XElement.Parse(rendered);

        Assert.IsTrue(query.HasTop);
        Assert.AreEqual(expected, pageSize);
        Assert.AreEqual(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), fetch.Attribute("top")!.Value);
        Assert.IsNull(fetch.Attribute("count"));
        Assert.IsNull(fetch.Attribute("page"));
        Assert.IsNull(fetch.Attribute("paging-cookie"));
    }

    [TestMethod]
    public void Render_DoesNotChangeTheParsedQuery()
    {
        var query = FetchQuery.Parse(Simple, AccessPolicy.Default);

        var first = query.Render(50, new PagingCursor(2, "c", 0, 50)).FetchXml;
        var second = query.Render(50, null).FetchXml;

        Assert.AreNotEqual(first, second);
        Assert.IsNull(XElement.Parse(second).Attribute("paging-cookie"));
    }

    [TestMethod]
    public void Parse_NullPolicy_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FetchQuery.Parse(Simple, null!));
    }
}
