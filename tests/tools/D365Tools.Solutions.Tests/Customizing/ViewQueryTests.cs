// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class ViewQueryTests
{
    internal const string Fetch =
        """
        <fetch version="1.0" mapping="logical">
          <entity name="acme_thing">
            <attribute name="acme_thingid" />
            <attribute name="acme_name" />
            <attribute name="createdon" />
            <order attribute="acme_name" descending="false" />
            <order attribute="createdon" descending="true" />
            <filter type="and">
              <condition attribute="statecode" operator="eq" value="0" />
              <condition attribute="acme_size" operator="in"><value>1</value><value>2</value></condition>
              <condition entityname="own" attribute="fullname" operator="not-null" />
              <filter type="or"><condition attribute="acme_name" operator="like" value="a%" /></filter>
            </filter>
            <link-entity name="systemuser" from="systemuserid" to="ownerid" link-type="outer" alias="own">
              <attribute name="fullname" />
              <filter><condition attribute="isdisabled" operator="eq" value="0" /></filter>
              <link-entity name="businessunit" from="businessunitid" to="businessunitid" alias="bu"><attribute name="name" /></link-entity>
            </link-entity>
          </entity>
        </fetch>
        """;

    internal const string Layout =
        """
        <grid name="resultset" object="10001" jump="acme_name" select="1" icon="1" preview="1">
          <row name="result" id="acme_thingid">
            <cell name="acme_name" width="300" />
            <cell name="createdon" width="125" />
            <cell name="own.fullname" width="150" />
            <cell name="bu.name" width="100" />
          </row>
        </grid>
        """;

    internal static readonly ViewTable Thing = new(
        "acme_thing",
        10001,
        "acme_thingid",
        "acme_name",
        new Dictionary<string, ViewColumnInfo>(StringComparer.OrdinalIgnoreCase)
        {
            ["acme_thingid"] = new(true, true),
            ["acme_name"] = new(true, true),
            ["createdon"] = new(true, true),
            ["statecode"] = new(true, true),
            ["acme_size"] = new(true, true),
            ["ownerid"] = new(true, true),
            ["owneridname"] = new(true, false),
            ["acme_secret"] = new(false, false),
        });

    [TestMethod]
    public void Parse_ReadsTheStructuredShape()
    {
        var query = ViewQuery.Parse(Fetch, Layout);

        Assert.AreEqual("acme_thing", query.Table);
        CollectionAssert.AreEqual(new[] { "acme_thing", "systemuser", "businessunit" }, query.Tables.ToArray());
        Assert.AreEqual(new ViewLayout("10001", "acme_name", "acme_thingid"), query.Layout);
        var shape = query.Shape();
        CollectionAssert.AreEqual(
            new[] { new ViewColumn("acme_name", 300), new ViewColumn("createdon", 125), new ViewColumn("own.fullname", 150), new ViewColumn("bu.name", 100) },
            shape.Columns.ToArray());
        CollectionAssert.AreEqual(new[] { new ViewSort("acme_name", false), new ViewSort("createdon", true) }, shape.Sort.ToArray());
        var filter = shape.Filter!;
        Assert.AreEqual(("and", false), (filter.Type, filter.QuickFind));
        Assert.AreEqual("statecode|eq|0", Text(filter.Conditions[0]));
        Assert.AreEqual("acme_size|in|1,2", Text(filter.Conditions[1]));
        Assert.AreEqual("own.fullname|not-null|", Text(filter.Conditions[2]));
        Assert.AreEqual("or", filter.Filters.Single().Type);
        var link = shape.Links.Single();
        Assert.AreEqual(("own", "systemuser", "systemuserid", "ownerid", "outer"), (link.Alias, link.Table, link.From, link.To, link.LinkType));
        Assert.AreEqual("isdisabled|eq|0", Text(link.Filter!.Conditions.Single()));
        Assert.AreEqual(("bu", "inner"), (link.Links.Single().Alias, link.Links.Single().LinkType));
        Assert.IsNull(link.Links.Single().Filter);
    }

    [TestMethod]
    public void Shape_DefaultsMissingParts_AndJoinsSeveralRootFilters()
    {
        var query = ViewQuery.Parse(
            "<fetch><entity name=\"t\"><order /><filter isquickfindfields=\"1\"><condition /></filter><filter type=\"or\" /><link-entity name=\"x\" /></entity></fetch>",
            "<grid><row><cell /><cell width=\"wide\" /></row></grid>");

        var shape = query.Shape();

        Assert.AreEqual(new ViewLayout(null, null, null), query.Layout);
        CollectionAssert.AreEqual(new[] { new ViewColumn(string.Empty, 0), new ViewColumn(string.Empty, 0) }, shape.Columns.ToArray());
        Assert.AreEqual(new ViewSort(string.Empty, false), shape.Sort.Single());
        Assert.AreEqual(("and", 0, 2), (shape.Filter!.Type, shape.Filter.Conditions.Count, shape.Filter.Filters.Count));
        Assert.IsTrue(shape.Filter.Filters[0].QuickFind);
        Assert.AreEqual("and", shape.Filter.Filters[0].Type);
        Assert.AreEqual("||", Text(shape.Filter.Filters[0].Conditions.Single()));
        Assert.AreEqual(("x", "x", string.Empty, string.Empty, "inner"), (shape.Links[0].Alias, shape.Links[0].Table, shape.Links[0].From, shape.Links[0].To, shape.Links[0].LinkType));
    }

    [TestMethod]
    [DataRow("<fetch><entity name=\"a\" /><entity name=\"b\" /></fetch>", "customizing.view.fetchInvalid")]
    [DataRow("<fetch><entity /></fetch>", "customizing.view.fetchInvalid")]
    [DataRow("<query><entity name=\"a\" /></query>", "customizing.view.fetchInvalid")]
    [DataRow("<fetch>", "customizing.view.xmlInvalid")]
    public void Parse_RejectsABrokenFetch(string fetch, string error)
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewQuery.Parse(fetch, Layout));

        Assert.AreEqual(error, exception.ErrorCode);
    }

    [TestMethod]
    [DataRow("<grid />")]
    [DataRow("<layout><row /></layout>")]
    public void Parse_RejectsABrokenLayout(string layout)
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewQuery.Parse(Fetch, layout));

        Assert.AreEqual("customizing.view.layoutInvalid", exception.ErrorCode);
    }

    [TestMethod]
    public void Empty_FetchesThePrimaryKey_WithTheTableGrid()
    {
        var query = ViewQuery.Empty(Thing);

        Assert.AreEqual("<fetch version=\"1.0\" mapping=\"logical\"><entity name=\"acme_thing\"><attribute name=\"acme_thingid\" /></entity></fetch>", query.FetchXml);
        Assert.AreEqual(
            "<grid name=\"resultset\" object=\"10001\" jump=\"acme_name\" select=\"1\" icon=\"1\" preview=\"1\"><row name=\"result\" id=\"acme_thingid\" /></grid>",
            query.LayoutXml);
        Assert.AreEqual("acme_thingid", ViewQuery.Empty(Thing with { PrimaryName = null }).Layout.Jump);
    }

    [TestMethod]
    public void Apply_ReplacesTheGivenSections_InDesignerOrder()
    {
        var spec = new ViewSpec
        {
            Links = [new ViewLink("own", "systemuser", "systemuserid", "ownerid", "outer") { Filter = new ViewFilter("and", [new("isdisabled", "eq", ["0"])], []) }],
            Columns = [new("own.fullname", 120), new("acme_thingid", 50), new("acme_name", 250), new("own.domainname", 80)],
            Sort = [new("acme_name", true)],
            ReplacesFilter = true,
            Filter = new ViewFilter("or", [new("acme_size", "in", ["3"]), new("own.fullname", "like", ["a%"]), new("createdon", "between", ["2026-01-01", "2026-02-01"])], [new ViewFilter("and", [new("statecode", "null", [])], [])]) { QuickFind = true },
        };

        var changed = ViewQuery.Parse(Fetch, Layout).Apply(spec);

        Assert.AreEqual(
            "<fetch version=\"1.0\" mapping=\"logical\"><entity name=\"acme_thing\"><attribute name=\"acme_thingid\" /><attribute name=\"acme_name\" />"
            + "<order attribute=\"acme_name\" descending=\"true\" />"
            + "<filter type=\"or\" isquickfindfields=\"1\"><condition attribute=\"acme_size\" operator=\"in\"><value>3</value></condition>"
            + "<condition entityname=\"own\" attribute=\"fullname\" operator=\"like\" value=\"a%\" />"
            + "<condition attribute=\"createdon\" operator=\"between\"><value>2026-01-01</value><value>2026-02-01</value></condition>"
            + "<filter type=\"and\"><condition attribute=\"statecode\" operator=\"null\" /></filter></filter>"
            + "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" visible=\"false\" link-type=\"outer\" alias=\"own\">"
            + "<attribute name=\"fullname\" /><attribute name=\"domainname\" /><filter type=\"and\"><condition attribute=\"isdisabled\" operator=\"eq\" value=\"0\" /></filter></link-entity>"
            + "</entity></fetch>",
            changed.FetchXml);
        Assert.AreEqual(
            "<grid name=\"resultset\" object=\"10001\" jump=\"acme_name\" select=\"1\" icon=\"1\" preview=\"1\"><row name=\"result\" id=\"acme_thingid\">"
            + "<cell name=\"own.fullname\" width=\"120\" /><cell name=\"acme_thingid\" width=\"50\" /><cell name=\"acme_name\" width=\"250\" /><cell name=\"own.domainname\" width=\"80\" /></row></grid>",
            changed.LayoutXml);
    }

    [TestMethod]
    public void Apply_EmptySpec_KeepsEverything_AndLeavesTheOriginalAlone()
    {
        var query = ViewQuery.Parse(Fetch, Layout);
        var before = query.FetchXml;

        var same = query.Apply(new ViewSpec());
        var unfiltered = query.Apply(new ViewSpec { ReplacesFilter = true });

        Assert.AreEqual(before, same.FetchXml);
        Assert.AreEqual(query.LayoutXml, same.LayoutXml);
        Assert.AreEqual(before, query.FetchXml);
        Assert.IsNull(unfiltered.Shape().Filter);
        Assert.AreEqual(1, unfiltered.Shape().Links.Count);
        Assert.IsTrue(new ViewSpec().IsEmpty);
        Assert.IsFalse(new ViewSpec { ReplacesFilter = true }.IsEmpty);
        Assert.IsFalse(new ViewSpec { Sort = [] }.IsEmpty);
        Assert.IsFalse(new ViewSpec { Links = [] }.IsEmpty);
        Assert.IsFalse(new ViewSpec { Columns = [] }.IsEmpty);
    }

    [TestMethod]
    public void Apply_Columns_FillNestedLinks_AndKeepOtherLinkChildren()
    {
        var changed = ViewQuery.Parse(Fetch, Layout).Apply(new ViewSpec { Columns = [new("bu.name", 90), new("bu.parentbusinessunitid", 90)] });

        var links = changed.Shape().Links;
        Assert.AreEqual(1, links.Count);
        StringAssert.Contains(
            changed.FetchXml,
            "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" link-type=\"outer\" alias=\"own\"><filter><condition attribute=\"isdisabled\" operator=\"eq\" value=\"0\" /></filter>"
            + "<link-entity name=\"businessunit\" from=\"businessunitid\" to=\"businessunitid\" alias=\"bu\"><attribute name=\"name\" /><attribute name=\"parentbusinessunitid\" /></link-entity></link-entity>",
            StringComparison.Ordinal);
        StringAssert.Contains(changed.FetchXml, "<entity name=\"acme_thing\"><attribute name=\"acme_thingid\" /><order", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Apply_ColumnOfAnUnknownAlias_Fails()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewQuery.Parse(Fetch, Layout).Apply(new ViewSpec { Columns = [new("nope.name", 90)] }));

        Assert.AreEqual("customizing.view.aliasUnknown", exception.ErrorCode);
        Assert.AreEqual("nope", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public void Apply_KeepsUnknownChildrenLast()
    {
        var query = ViewQuery.Parse("<fetch><entity name=\"t\"><all-attributes /><attribute name=\"tid\" /></entity></fetch>", "<grid><row id=\"tid\" /></grid>");

        var changed = query.Apply(new ViewSpec { Sort = [new("tid", false)] });

        Assert.AreEqual("<fetch><entity name=\"t\"><attribute name=\"tid\" /><order attribute=\"tid\" descending=\"false\" /><all-attributes /></entity></fetch>", changed.FetchXml);
    }

    [TestMethod]
    public void QueryTypes_NameAndCodeRoundTrip()
    {
        Assert.AreEqual("public", ViewQueryTypes.Name(ViewQueryTypes.Public));
        Assert.AreEqual("quickFind", ViewQueryTypes.Name(ViewQueryTypes.QuickFind));
        Assert.AreEqual("lookup", ViewQueryTypes.Name(ViewQueryTypes.Lookup));
        Assert.AreEqual("offlineTemplate", ViewQueryTypes.Name(8192));
        Assert.AreEqual("other", ViewQueryTypes.Name(3));
        Assert.AreEqual(ViewQueryTypes.AdvancedFind, ViewQueryTypes.Code("ADVANCEDFIND"));
        Assert.AreEqual(ViewQueryTypes.Associated, ViewQueryTypes.Code("associated"));
        Assert.IsNull(ViewQueryTypes.Code("nope"));
    }

    [TestMethod]
    public void Schema_FindsTablesWithoutRegardToCase()
    {
        var schema = new ViewSchema([Thing]);

        Assert.AreSame(Thing, schema.Table("ACME_THING"));
        Assert.IsNull(schema.Table("other"));
    }

    [TestMethod]
    public void Operators_KnowTheirArity()
    {
        Assert.IsTrue(ViewOperators.Accepts("eq", 1));
        Assert.IsFalse(ViewOperators.Accepts("eq", 0));
        Assert.IsFalse(ViewOperators.Accepts("eq", 2));
        Assert.IsTrue(ViewOperators.Accepts("null", 0));
        Assert.IsFalse(ViewOperators.Accepts("null", 1));
        Assert.IsTrue(ViewOperators.Accepts("between", 2));
        Assert.IsFalse(ViewOperators.Accepts("between", 1));
        Assert.IsFalse(ViewOperators.Accepts("between", 3));
        Assert.IsTrue(ViewOperators.Accepts("in", 1));
        Assert.IsTrue(ViewOperators.Accepts("in", 40));
        Assert.IsFalse(ViewOperators.Accepts("in", 0));
        Assert.IsFalse(ViewOperators.Accepts("nope", 1));
        Assert.IsTrue(ViewOperators.IsList("in"));
        Assert.IsTrue(ViewOperators.IsList("between"));
        Assert.IsFalse(ViewOperators.IsList("eq"));
        Assert.IsFalse(ViewOperators.IsList("nope"));
        Assert.IsTrue(ViewOperators.IsKnown("last-x-days"));
        Assert.IsFalse(ViewOperators.IsKnown("EQ"));
        Assert.AreEqual(ViewOperators.Names.Count(), ViewOperators.Names.Distinct().Count());
        CollectionAssert.IsSubsetOf(new[] { "eq-userid", "this-year", "olderthan-x-days", "contain-values", "in-fiscal-period-and-year" }, ViewOperators.Names.ToArray());
    }

    private static string Text(ViewCondition condition) => condition.Column + "|" + condition.Operator + "|" + string.Join(",", condition.Values);

    [TestMethod]
    public void QueryTypes_KnowEveryName()
    {
        var names = new Dictionary<int, string>
        {
            [0] = "public", [1] = "advancedFind", [2] = "associated", [4] = "quickFind", [8] = "reporting", [16] = "offlineFilters", [64] = "lookup",
            [128] = "appointmentBook", [256] = "outlookFilters", [512] = "addressBookFilters", [1024] = "mainWithoutSubject", [2048] = "other",
            [4096] = "interactiveWorkflow", [8192] = "offlineTemplate", [16384] = "customDefined", [65536] = "exportFieldTranslations", [131072] = "outlookTemplate",
        };

        foreach (var (code, name) in names)
        {
            Assert.AreEqual(name, ViewQueryTypes.Name(code));
            Assert.AreEqual(code, ViewQueryTypes.Code(name));
        }
    }

    [TestMethod]
    public void SplitColumn_SeparatesTheAlias()
    {
        Assert.AreEqual((null, "acme_name"), ViewQuery.SplitColumn("acme_name"));
        Assert.AreEqual(("own", "fullname"), ViewQuery.SplitColumn("own.fullname"));
        Assert.AreEqual((string.Empty, "x"), ViewQuery.SplitColumn(".x"));
        Assert.AreEqual(("a", "b.c"), ViewQuery.SplitColumn("a.b.c"));
    }

    [TestMethod]
    public void Arguments_MustNotBeNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ViewQuery.Empty(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ViewQuery.Parse(Fetch, Layout).Apply(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ViewChecks.Check(null!, "acme_thing", ViewQueryTypes.Public, null));
    }

    [TestMethod]
    public void Parse_DropsIndentation_ButKeepsValues()
    {
        var query = ViewQuery.Parse(
            "<fetch>\n  <entity name=\"acme_thing\">\n    <attribute name=\"acme_thingid\" />\n    <filter>note<condition attribute=\"acme_name\" operator=\"in\"><value> </value></condition></filter>\n  </entity>\n</fetch>",
            "<grid>\n  <row id=\"acme_thingid\" />\n</grid>");

        Assert.AreEqual(
            "<fetch><entity name=\"acme_thing\"><attribute name=\"acme_thingid\" /><filter>note<condition attribute=\"acme_name\" operator=\"in\"><value> </value></condition></filter></entity></fetch>",
            query.FetchXml);
        Assert.AreEqual("<grid><row id=\"acme_thingid\" /></grid>", query.LayoutXml);
    }

    [TestMethod]
    public void Parse_LinksWithoutNameOrAlias_HaveEmptyNames()
    {
        var query = ViewQuery.Parse("<fetch><entity name=\"acme_thing\"><link-entity from=\"a\" to=\"b\" /></entity></fetch>", "<grid><row id=\"acme_thingid\" /></grid>");

        CollectionAssert.AreEqual(new[] { "acme_thing", string.Empty }, query.Tables.ToArray());
        var link = query.Shape().Links.Single();
        Assert.AreEqual((string.Empty, string.Empty, "a", "b"), (link.Alias, link.Table, link.From, link.To));
    }

    [TestMethod]
    public void Apply_LinksWithoutFilter_AndAliasedConditions()
    {
        var query = ViewQuery.Empty(Thing).Apply(new ViewSpec
        {
            Links = [new ViewLink("u", "systemuser", "systemuserid", "ownerid", "inner")],
            Filter = new ViewFilter("and", [new ViewCondition("u.fullname", "null", []), new ViewCondition(".x", "null", [])], []),
            ReplacesFilter = true,
        });

        StringAssert.Contains(query.FetchXml, "<filter type=\"and\"><condition entityname=\"u\" attribute=\"fullname\" operator=\"null\" /><condition entityname=\"\" attribute=\"x\" operator=\"null\" /></filter>", StringComparison.Ordinal);
        StringAssert.Contains(query.FetchXml, "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" visible=\"false\" link-type=\"inner\" alias=\"u\" /></entity>", StringComparison.Ordinal);
    }
}
