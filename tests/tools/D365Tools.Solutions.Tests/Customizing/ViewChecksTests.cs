// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class ViewChecksTests
{
    private static readonly ViewSchema Schema = new(
    [
        ViewQueryTests.Thing,
        new ViewTable("systemuser", 8, "systemuserid", "fullname", Columns("systemuserid", "fullname", "isdisabled", "businessunitid")),
        new ViewTable("businessunit", 10, "businessunitid", "name", Columns("businessunitid", "name")),
    ]);

    private static Dictionary<string, ViewColumnInfo> Columns(params string[] names) =>
        names.ToDictionary(name => name, _ => new ViewColumnInfo(true, true), StringComparer.OrdinalIgnoreCase);

    private static string Fetch(string inner) => "<fetch><entity name=\"acme_thing\"><attribute name=\"acme_thingid\" /><attribute name=\"acme_name\" />" + inner + "</entity></fetch>";

    private static string Layout(string cells = "<cell name=\"acme_name\" width=\"100\" />", string grid = "object=\"10001\" jump=\"acme_name\"", string rowId = "acme_thingid") =>
        "<grid " + grid + "><row id=\"" + rowId + "\">" + cells + "</row></grid>";

    private static string Error(string fetch, string layout, int queryType = ViewQueryTypes.Public, bool schema = true, string table = "acme_thing")
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewChecks.Check(ViewQuery.Parse(fetch, layout), table, queryType, schema ? Schema : null));
        return exception.ErrorCode + ":" + string.Join(",", exception.Error.Arguments.Select(argument => argument.Name + "=" + argument.Value));
    }

    [TestMethod]
    public void Check_AcceptsAConsistentView_WithAndWithoutMetadata()
    {
        var query = ViewQuery.Parse(ViewQueryTests.Fetch, ViewQueryTests.Layout);
        var schema = new ViewSchema([.. new[] { "acme_thing", "systemuser", "businessunit" }.Select(name => Schema.Table(name)!)]);

        ViewChecks.Check(query, "ACME_THING", ViewQueryTypes.Public, schema);
        ViewChecks.Check(query, "acme_thing", ViewQueryTypes.Lookup, null);
    }

    [TestMethod]
    public void Check_LayoutWithoutTypeCode_IsAccepted()
    {
        ViewChecks.Check(ViewQuery.Parse(Fetch(string.Empty), Layout(grid: "jump=\"acme_name\"")), "acme_thing", ViewQueryTypes.Public, Schema);
    }

    [TestMethod]
    public void Check_TableWithoutPrimaryName_SkipsTheJumpCheck()
    {
        var schema = new ViewSchema([ViewQueryTests.Thing with { PrimaryName = null }]);

        ViewChecks.Check(ViewQuery.Parse(Fetch(string.Empty), Layout(grid: "jump=\"createdon\"")), "acme_thing", ViewQueryTypes.Public, schema);
    }

    [TestMethod]
    public void Check_Structure()
    {
        Assert.AreEqual("customizing.view.tableMismatch:table=acme_thing,expected=acme_other", Error(Fetch(string.Empty), Layout(), table: "acme_other"));
        Assert.AreEqual("customizing.view.rowIdNotFetched:column=acme_name2", Error(Fetch(string.Empty), Layout(rowId: "acme_name2"), schema: false));
        Assert.AreEqual("customizing.view.rowIdNotFetched:column=", Error(Fetch(string.Empty), "<grid><row><cell name=\"acme_name\" width=\"1\" /></row></grid>", schema: false));
        Assert.AreEqual("customizing.view.columnDuplicate:column=ACME_NAME", Error(Fetch(string.Empty), Layout("<cell name=\"acme_name\" width=\"1\" /><cell name=\"ACME_NAME\" width=\"1\" />"), schema: false));
        Assert.AreEqual("customizing.view.columnWidthInvalid:column=acme_name", Error(Fetch(string.Empty), Layout("<cell name=\"acme_name\" width=\"0\" />"), schema: false));
        Assert.AreEqual("customizing.view.columnNotFetched:column=createdon", Error(Fetch(string.Empty), Layout("<cell name=\"createdon\" width=\"1\" />"), schema: false));
        Assert.AreEqual(
            "customizing.view.columnNotFetched:column=own.name",
            Error(Fetch("<link-entity name=\"systemuser\" alias=\"own\"><attribute name=\"fullname\" /></link-entity>"), Layout("<cell name=\"own.name\" width=\"1\" />"), schema: false));
    }

    [TestMethod]
    public void Check_LinkWithoutAlias_IsAddressedByItsTableName()
    {
        var fetch = Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\"><attribute name=\"fullname\" /></link-entity>");

        ViewChecks.Check(ViewQuery.Parse(fetch, Layout("<cell name=\"systemuser.fullname\" width=\"1\" />")), "acme_thing", ViewQueryTypes.Public, Schema);
    }

    [TestMethod]
    public void Check_Conditions()
    {
        Assert.AreEqual("customizing.view.operatorUnknown:operator=", Error(Fetch("<filter><condition attribute=\"acme_name\" /></filter>"), Layout(), schema: false));
        Assert.AreEqual("customizing.view.operatorUnknown:operator=equals", Error(Fetch("<filter><condition attribute=\"acme_name\" operator=\"equals\" value=\"1\" /></filter>"), Layout(), schema: false));
        Assert.AreEqual("customizing.view.operatorValues:operator=eq,column=acme_name", Error(Fetch("<filter><condition attribute=\"acme_name\" operator=\"eq\" /></filter>"), Layout(), schema: false));
        Assert.AreEqual("customizing.view.operatorValues:operator=null,column=acme_name", Error(Fetch("<filter><condition attribute=\"acme_name\" operator=\"null\" value=\"x\" /></filter>"), Layout(), schema: false));
        Assert.AreEqual(
            "customizing.view.operatorValues:operator=between,column=createdon",
            Error(Fetch("<filter><filter><condition attribute=\"createdon\" operator=\"between\"><value>1</value></condition></filter></filter>"), Layout(), schema: false));
        Assert.AreEqual("customizing.view.aliasUnknown:alias=own", Error(Fetch("<filter><condition entityname=\"own\" attribute=\"fullname\" operator=\"null\" /></filter>"), Layout(), schema: false));
    }

    [TestMethod]
    public void Check_QuickFind()
    {
        const string search = "<filter type=\"or\" isquickfindfields=\"1\"><condition attribute=\"acme_name\" operator=\"like\" value=\"{0}\" /></filter>";
        ViewChecks.Check(ViewQuery.Parse(Fetch("<filter><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /></filter>" + search), Layout()), "acme_thing", ViewQueryTypes.QuickFind, Schema);
        ViewChecks.Check(ViewQuery.Parse(Fetch(search.Replace("\"1\"", "\"true\"", StringComparison.Ordinal)), Layout()), "acme_thing", ViewQueryTypes.QuickFind, null);

        const string missing = "customizing.view.quickFindMissing:placeholder={0}";
        Assert.AreEqual(missing, Error(Fetch(string.Empty), Layout(), ViewQueryTypes.QuickFind));
        Assert.AreEqual(missing, Error(Fetch(search + search), Layout(), ViewQueryTypes.QuickFind));
        Assert.AreEqual(missing, Error(Fetch("<filter isquickfindfields=\"1\" />"), Layout(), ViewQueryTypes.QuickFind));
        Assert.AreEqual(missing, Error(Fetch("<filter isquickfindfields=\"1\"><condition attribute=\"acme_name\" operator=\"like\" value=\"{0}\" /><condition attribute=\"createdon\" operator=\"on\" value=\"2026-01-01\" /></filter>"), Layout(), ViewQueryTypes.QuickFind));
        Assert.AreEqual(missing, Error(Fetch(search + "<filter><condition attribute=\"acme_size\" operator=\"in\"><value>{0}</value></condition></filter>"), Layout(), ViewQueryTypes.QuickFind));

        const string notAllowed = "customizing.view.quickFindNotAllowed:placeholder={0}";
        Assert.AreEqual(notAllowed, Error(Fetch(search), Layout()));
        Assert.AreEqual(notAllowed, Error(Fetch("<filter isquickfindfields=\"1\"><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /></filter>"), Layout()));
        Assert.AreEqual(notAllowed, Error(Fetch("<filter><condition attribute=\"acme_name\" operator=\"like\" value=\"{0}\" /></filter>"), Layout(), ViewQueryTypes.Lookup));
        Assert.AreEqual(notAllowed, Error(Fetch("<filter><condition attribute=\"acme_size\" operator=\"in\"><value>{0}</value></condition></filter>"), Layout()));
    }

    [TestMethod]
    public void Check_Metadata()
    {
        Assert.AreEqual("customizing.view.tableUnknown:table=acme_thing", TableUnknown());
        Assert.AreEqual("customizing.view.objectTypeMismatch:value=1,expected=10001", Error(Fetch(string.Empty), Layout(grid: "object=\"1\" jump=\"acme_name\"")));
        Assert.AreEqual("customizing.view.rowIdMismatch:value=acme_name,expected=acme_thingid", Error(Fetch(string.Empty), Layout(rowId: "acme_name")));
        Assert.AreEqual("customizing.view.jumpMismatch:value=createdon,expected=acme_name", Error(Fetch(string.Empty), Layout(grid: "object=\"10001\" jump=\"createdon\"")));
        Assert.AreEqual("customizing.view.jumpMismatch:value=,expected=acme_name", Error(Fetch(string.Empty), Layout(grid: "object=\"10001\"")));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=acme_nope", Error(Fetch("<attribute name=\"acme_nope\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=acme_nope", Error(Fetch("<order attribute=\"acme_nope\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=acme_nope", Error(Fetch("<filter><filter><condition attribute=\"acme_nope\" operator=\"null\" /></filter></filter>"), Layout()));
        Assert.AreEqual("customizing.view.columnNotReadable:table=acme_thing,column=acme_secret", Error(Fetch("<attribute name=\"acme_secret\" />"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnNotForGrid:table=acme_thing,column=owneridname",
            Error(Fetch("<attribute name=\"owneridname\" />"), Layout("<cell name=\"owneridname\" width=\"1\" />")));
        Assert.AreEqual("customizing.view.tableUnknown:table=team", Error(Fetch("<link-entity name=\"team\" from=\"teamid\" to=\"ownerid\" alias=\"t\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=systemuser,column=nope", Error(Fetch("<link-entity name=\"systemuser\" from=\"nope\" to=\"ownerid\" alias=\"u\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=nope", Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"nope\" alias=\"u\" />"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=systemuser,column=nope",
            Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\"><attribute name=\"nope\" /></link-entity>"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=systemuser,column=nope",
            Error(Fetch("<filter><condition entityname=\"u\" attribute=\"nope\" operator=\"null\" /></filter><link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\" />"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=systemuser,column=nope",
            Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\"><filter><condition attribute=\"nope\" operator=\"null\" /></filter></link-entity>"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=systemuser,column=nope",
            Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\"><link-entity name=\"businessunit\" from=\"businessunitid\" to=\"nope\" alias=\"b\" /></link-entity>"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=businessunit,column=nope",
            Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\"><link-entity name=\"businessunit\" from=\"businessunitid\" to=\"businessunitid\" alias=\"b\"><attribute name=\"nope\" /></link-entity></link-entity>"), Layout("<cell name=\"b.nope\" width=\"1\" />")));
    }

    [TestMethod]
    public void Check_GridColumnsOfLinkedTables_NeedTheGridFlag()
    {
        var schema = new ViewSchema([ViewQueryTests.Thing, new ViewTable("systemuser", 8, "systemuserid", "fullname", new Dictionary<string, ViewColumnInfo> { ["systemuserid"] = new(true, true), ["fullname"] = new(true, false) })]);
        var query = ViewQuery.Parse(
            Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\"><attribute name=\"fullname\" /></link-entity>"),
            Layout("<cell name=\"u.fullname\" width=\"1\" />"));

        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewChecks.Check(query, "acme_thing", ViewQueryTypes.Public, schema));

        Assert.AreEqual("customizing.view.columnNotForGrid", exception.ErrorCode);
    }

    private static string TableUnknown()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => ViewChecks.Check(ViewQuery.Parse(Fetch(string.Empty), Layout()), "acme_thing", ViewQueryTypes.Public, new ViewSchema([])));
        return exception.ErrorCode + ":" + string.Join(",", exception.Error.Arguments.Select(argument => argument.Name + "=" + argument.Value));
    }

    [TestMethod]
    public void Check_ColumnsOutsideTheGrid_NeedNoGridFlag()
    {
        var schema = new ViewSchema(
        [
            ViewQueryTests.Thing,
            new ViewTable("systemuser", 8, "systemuserid", "fullname", new Dictionary<string, ViewColumnInfo> { ["systemuserid"] = new(true, false), ["fullname"] = new(true, false) }),
        ]);
        var fetch = Fetch(
            "<attribute name=\"owneridname\" /><order attribute=\"owneridname\" /><filter><condition attribute=\"owneridname\" operator=\"null\" /><condition entityname=\"u\" attribute=\"fullname\" operator=\"null\" /></filter>"
            + "<link-entity name=\"systemuser\" from=\"systemuserid\" to=\"owneridname\" alias=\"u\"><attribute name=\"fullname\" /></link-entity>");

        ViewChecks.Check(ViewQuery.Parse(fetch, Layout()), "acme_thing", ViewQueryTypes.Public, schema);
    }

    [TestMethod]
    public void Check_MissingNames_AreReportedEmpty()
    {
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=", Error(Fetch("<attribute />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=", Error(Fetch("<order />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=", Error(Fetch("<filter><condition operator=\"null\" /></filter>"), Layout()));
        Assert.AreEqual("customizing.view.tableUnknown:table=", Error(Fetch("<link-entity from=\"a\" to=\"ownerid\" alias=\"u\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=systemuser,column=", Error(Fetch("<link-entity name=\"systemuser\" to=\"ownerid\" alias=\"u\" />"), Layout()));
        Assert.AreEqual("customizing.view.columnUnknown:table=acme_thing,column=", Error(Fetch("<link-entity name=\"systemuser\" from=\"systemuserid\" alias=\"u\" />"), Layout()));
        Assert.AreEqual(
            "customizing.view.columnUnknown:table=systemuser,column=",
            Error(Fetch("<filter><condition entityname=\"u\" operator=\"null\" /></filter><link-entity name=\"systemuser\" from=\"systemuserid\" to=\"ownerid\" alias=\"u\" />"), Layout()));
    }
}
