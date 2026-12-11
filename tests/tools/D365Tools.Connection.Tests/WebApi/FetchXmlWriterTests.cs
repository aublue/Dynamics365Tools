// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.Connection.WebApi;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class FetchXmlWriterTests
{
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [TestMethod]
    public void Write_FullQuery()
    {
        var query = new QueryExpression("account")
        {
            ColumnSet = new ColumnSet("name", "revenue"),
            Distinct = true,
            NoLock = true,
            TopCount = 5,
        };
        query.Criteria.AddCondition("name", ConditionOperator.Like, "a%");
        var nested = new FilterExpression(LogicalOperator.Or);
        nested.AddCondition("statecode", ConditionOperator.Equal, 0);
        nested.AddCondition("parentaccountid", ConditionOperator.Null);
        nested.AddFilter(new FilterExpression());
        query.Criteria.AddFilter(nested);
        query.AddOrder("name", OrderType.Descending);
        query.AddOrder("revenue", OrderType.Ascending);
        var owner = query.AddLink("systemuser", "owninguser", "systemuserid", JoinOperator.LeftOuter);
        owner.Columns = new ColumnSet("fullname");
        owner.LinkCriteria.AddCondition("isdisabled", ConditionOperator.Equal, false);
        var unit = owner.AddLink("businessunit", "businessunitid", "businessunitid");
        unit.EntityAlias = "unit";
        unit.Columns = new ColumnSet(true);
        unit.Orders.Add(new OrderExpression("name", OrderType.Ascending));
        query.AddLink("systemuser", "createdby", "systemuserid");

        Assert.AreEqual(
            "<fetch mapping=\"logical\" distinct=\"true\" no-lock=\"true\" top=\"5\"><entity name=\"account\">"
            + "<attribute name=\"name\" /><attribute name=\"revenue\" />"
            + "<order attribute=\"name\" descending=\"true\" /><order attribute=\"revenue\" descending=\"false\" />"
            + "<filter type=\"and\"><condition attribute=\"name\" operator=\"like\" value=\"a%\" />"
            + "<filter type=\"or\"><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /><condition attribute=\"parentaccountid\" operator=\"null\" /></filter></filter>"
            + "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"owninguser\" link-type=\"outer\" alias=\"systemuser1\">"
            + "<attribute name=\"fullname\" /><filter type=\"and\"><condition attribute=\"isdisabled\" operator=\"eq\" value=\"0\" /></filter>"
            + "<link-entity name=\"businessunit\" from=\"businessunitid\" to=\"businessunitid\" link-type=\"inner\" alias=\"unit\"><all-attributes /><order attribute=\"name\" descending=\"false\" /></link-entity>"
            + "</link-entity>"
            + "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"createdby\" link-type=\"inner\" alias=\"systemuser2\" />"
            + "</entity></fetch>",
            FetchXmlWriter.Write(query));
    }

    [TestMethod]
    public void Write_Minimal_HasNoOptionalAttributes()
    {
        Assert.AreEqual(
            "<fetch mapping=\"logical\"><entity name=\"account\" /></fetch>",
            FetchXmlWriter.Write(new QueryExpression("account") { ColumnSet = null! }));
    }

    [TestMethod]
    public void Write_Paging()
    {
        var query = new QueryExpression("account") { ColumnSet = new ColumnSet(true), PageInfo = new PagingInfo { Count = 50, PageNumber = 3, PagingCookie = "<cookie page=\"2\" />", ReturnTotalRecordCount = true } };

        Assert.AreEqual(
            "<fetch mapping=\"logical\" count=\"50\" page=\"3\" paging-cookie=\"&lt;cookie page=&quot;2&quot; /&gt;\" returntotalrecordcount=\"true\"><entity name=\"account\"><all-attributes /></entity></fetch>",
            FetchXmlWriter.Write(query));
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 1)]
    public void Write_PagingFirstPage(int pageNumber, int written)
    {
        var query = new QueryExpression("account") { ColumnSet = new ColumnSet(true), PageInfo = new PagingInfo { Count = 1, PageNumber = pageNumber } };

        StringAssert.StartsWith(FetchXmlWriter.Write(query), "<fetch mapping=\"logical\" count=\"1\" page=\"" + written + "\"><");
    }

    [TestMethod]
    public void Write_PagingWithoutCount_IsIgnored()
    {
        var query = new QueryExpression("account") { ColumnSet = new ColumnSet(true), PageInfo = new PagingInfo { Count = 0, PageNumber = 2, PagingCookie = "x" } };

        Assert.AreEqual("<fetch mapping=\"logical\"><entity name=\"account\"><all-attributes /></entity></fetch>", FetchXmlWriter.Write(query));
    }

    [TestMethod]
    public void Write_MultipleValuesAndEntityName()
    {
        var query = new QueryExpression("account") { ColumnSet = new ColumnSet(true) };
        query.Criteria.AddCondition("name", ConditionOperator.In, "a");
        query.Criteria.AddCondition("name", ConditionOperator.NotIn, "a", "b");
        query.Criteria.AddCondition("revenue", ConditionOperator.Between, 1, 2);
        query.Criteria.AddCondition("unit", "name", ConditionOperator.Equal, "x");

        var xml = FetchXmlWriter.Write(query);

        StringAssert.Contains(xml, "<condition attribute=\"name\" operator=\"in\"><value>a</value></condition>");
        StringAssert.Contains(xml, "<condition attribute=\"name\" operator=\"not-in\"><value>a</value><value>b</value></condition>");
        StringAssert.Contains(xml, "<condition attribute=\"revenue\" operator=\"between\"><value>1</value><value>2</value></condition>");
        StringAssert.Contains(xml, "<condition attribute=\"name\" operator=\"eq\" entityname=\"unit\" value=\"x\" />");
    }

    [TestMethod]
    public void Write_EveryMappedOperator()
    {
        (ConditionOperator Operator, string Name)[] operators =
        [
            (ConditionOperator.NotEqual, "ne"), (ConditionOperator.GreaterThan, "gt"), (ConditionOperator.GreaterEqual, "ge"),
            (ConditionOperator.LessThan, "lt"), (ConditionOperator.LessEqual, "le"), (ConditionOperator.NotLike, "not-like"),
            (ConditionOperator.BeginsWith, "begins-with"), (ConditionOperator.DoesNotBeginWith, "not-begin-with"),
            (ConditionOperator.EndsWith, "ends-with"), (ConditionOperator.DoesNotEndWith, "not-end-with"),
            (ConditionOperator.NotBetween, "not-between"), (ConditionOperator.NotNull, "not-null"), (ConditionOperator.On, "on"),
            (ConditionOperator.OnOrBefore, "on-or-before"), (ConditionOperator.OnOrAfter, "on-or-after"),
            (ConditionOperator.EqualUserId, "eq-userid"), (ConditionOperator.NotEqualUserId, "ne-userid"),
            (ConditionOperator.EqualBusinessId, "eq-businessid"), (ConditionOperator.NotEqualBusinessId, "ne-businessid"),
            (ConditionOperator.Under, "under"), (ConditionOperator.Above, "above"),
            (ConditionOperator.ContainValues, "contain-values"), (ConditionOperator.DoesNotContainValues, "not-contain-values"),
        ];
        foreach (var (op, name) in operators)
        {
            var query = new QueryExpression("account") { ColumnSet = new ColumnSet(true) };
            query.Criteria.AddCondition("a", op);

            StringAssert.Contains(FetchXmlWriter.Write(query), "operator=\"" + name + "\"", op.ToString());
        }
    }

    [TestMethod]
    public void Write_UnsupportedOperatorOrJoin_Throws()
    {
        var unmapped = new QueryExpression("account") { ColumnSet = new ColumnSet(true) };
        unmapped.Criteria.AddCondition("a", ConditionOperator.Today);
        var compare = new QueryExpression("account") { ColumnSet = new ColumnSet(true) };
        compare.Criteria.AddCondition(new ConditionExpression("a", ConditionOperator.Equal, true, "b"));
        var join = new QueryExpression("account") { ColumnSet = new ColumnSet(true) };
        join.AddLink("contact", "accountid", "parentcustomerid", JoinOperator.Natural);

        Assert.AreEqual("operator Today", Feature(() => FetchXmlWriter.Write(unmapped)));
        Assert.AreEqual("operator Equal", Feature(() => FetchXmlWriter.Write(compare)));
        Assert.AreEqual("join Natural", Feature(() => FetchXmlWriter.Write(join)));
    }

    [TestMethod]
    public void Write_QueryByAttribute()
    {
        var query = new QueryByAttribute("account") { ColumnSet = new ColumnSet("name"), TopCount = 2 };
        query.AddAttributeValue("name", "a");
        query.AddAttributeValue("statecode", 0);
        query.AddOrder("name", OrderType.Ascending);

        Assert.AreEqual(
            "<fetch mapping=\"logical\" top=\"2\"><entity name=\"account\"><attribute name=\"name\" /><order attribute=\"name\" descending=\"false\" />"
            + "<filter type=\"and\"><condition attribute=\"name\" operator=\"eq\" value=\"a\" /><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /></filter></entity></fetch>",
            FetchXmlWriter.Write(query));
    }

    [TestMethod]
    public void Text_FormatsValues()
    {
        Assert.AreEqual("2024-05-06T07:08:09Z", FetchXmlWriter.Text(new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc)));
        Assert.AreEqual("2024-05-06T07:08:09Z", FetchXmlWriter.Text(new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Unspecified)));
        Assert.AreEqual("1", FetchXmlWriter.Text(true));
        Assert.AreEqual("0", FetchXmlWriter.Text(false));
        Assert.AreEqual(Id.ToString(), FetchXmlWriter.Text(new EntityReference("account", Id)));
        Assert.AreEqual(Id.ToString(), FetchXmlWriter.Text(Id));
        Assert.AreEqual("3", FetchXmlWriter.Text(new OptionSetValue(3)));
        Assert.AreEqual("1.5", FetchXmlWriter.Text(new Money(1.5m)));
        Assert.AreEqual("1.5", FetchXmlWriter.Text(1.5m));
        Assert.AreEqual("2", FetchXmlWriter.Text(AttributeTypeCode.DateTime));
    }

    [TestMethod]
    public void Utc_ConvertsLocalAndKeepsOthers()
    {
        var local = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Local);

        Assert.AreEqual(local.ToUniversalTime(), EntityJsonWriter.Utc(local));
        Assert.AreEqual(DateTimeKind.Utc, EntityJsonWriter.Utc(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)).Kind);
        Assert.AreEqual(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), EntityJsonWriter.Utc(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)));
    }

    [TestMethod]
    public void FetchQuery_ParsesTableAndAliases()
    {
        var query = FetchQuery.Parse(
            "<fetch><entity name='contact'><link-entity name='account' from='a' to='b'><link-entity name='account' alias='second' from='a' to='b'/></link-entity>"
            + "<link-entity name='account' from='a' to='b'/><link-entity name='systemuser' from='a' to='b'/></entity></fetch>");

        Assert.AreEqual("contact", query.Table);
        CollectionAssert.AreEquivalent(new[] { "account1", "second", "account3", "systemuser1" }, query.Aliases.Keys.ToArray());
        Assert.AreEqual("account", query.Aliases["second"]);
        Assert.AreEqual("systemuser", query.Aliases["systemuser1"]);
    }

    [TestMethod]
    public void FetchQuery_FromEachQueryType()
    {
        var fetch = "<fetch><entity name='account'/></fetch>";

        Assert.AreEqual(fetch, FetchQuery.From(new FetchExpression(fetch)).FetchXml);
        Assert.AreEqual("account", FetchQuery.From(new QueryExpression("account")).Table);
        Assert.AreEqual("lead", FetchQuery.From(new QueryByAttribute("lead")).Table);
        Assert.AreEqual(nameof(QueryBase), Feature(() => FetchQuery.From(null!)));
    }

    [TestMethod]
    public void Write_NullQueries_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FetchXmlWriter.Write((QueryExpression)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FetchXmlWriter.Write((QueryByAttribute)null!));
    }

    private static object? Feature(Action action)
    {
        var exception = Assert.ThrowsExactly<D365Exception>(action);
        Assert.AreEqual(ConnectionErrorKeys.WebApiQueryUnsupported, exception.Error.Key);
        return exception.Error.Arguments.Single().Value;
    }
}
