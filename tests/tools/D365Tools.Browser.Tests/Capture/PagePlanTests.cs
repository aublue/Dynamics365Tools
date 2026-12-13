// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Browser.Tests.Capture;

[TestClass]
public sealed class PagePlanTests
{
    private static readonly Guid Record = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid Other = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    [TestMethod]
    public void Selectors_AreTheUnifiedInterfaceOnes()
    {
        Assert.AreEqual("ul[data-id='CommandBar']:not([data-id='topBar'] *)", PagePlan.CommandBarSelector);
        Assert.AreEqual("[data-id='notificationWrapper']", PagePlan.NotificationSelector);
    }

    [TestMethod]
    public void Form_OfARecord_HasIdsAndApp()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "dtm5_test", RecordId = Record, FormId = Other, AppId = Record });

        Assert.AreEqual(
            "main.aspx?forceUCI=1&pagetype=entityrecord&etn=dtm5_test&id=11111111-2222-3333-4444-555555555555"
            + "&formid=aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee&appid=11111111-2222-3333-4444-555555555555",
            plan.RelativeUrl);
        Assert.AreEqual("[data-id='editFormRoot'] [data-id^='tablist-']", plan.ReadySelector);
        Assert.IsNull(plan.TabSelector);
        Assert.IsNull(plan.ElementSelector);
    }

    [TestMethod]
    public void Form_New_HasNoId()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "dtm5_test" });

        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=entityrecord&etn=dtm5_test", plan.RelativeUrl);
    }

    [TestMethod]
    public void Form_Tab_SelectsAndCropsThePanel()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "t", Tab = "general" });

        Assert.AreEqual("[data-id='tablist-general']", plan.TabSelector);
        Assert.AreEqual("[data-id='tabpanel-general']", plan.ElementSelector);
    }

    [TestMethod]
    public void Form_Section_CropsTheSection()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "t", Tab = "general", Section = "{f1e0405d-98d4}" });

        Assert.AreEqual("[data-id='tablist-general']", plan.TabSelector);
        Assert.AreEqual("section[data-id='{f1e0405d-98d4}']", plan.ElementSelector);
    }

    [TestMethod]
    public void Form_Control_WinsOverSection()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "t", Section = "s", Control = "dtm5_name" });

        Assert.AreEqual(
            "[data-id='dtm5_name-FieldSectionItemContainer'], [data-id='dataSetRoot_dtm5_name'], [data-id='dtm5_name']",
            plan.ElementSelector);
    }

    [TestMethod]
    public void Form_CommandBar_WinsOverControl()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = "t", Control = "c", CommandBar = true });

        Assert.AreEqual(PagePlan.CommandBarSelector, plan.ElementSelector);
    }

    [TestMethod]
    public void View_WithId_IsASystemView()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.View, Table = "dtm5_test", ViewId = Other, CommandBar = true });

        Assert.AreEqual(
            "main.aspx?forceUCI=1&pagetype=entitylist&etn=dtm5_test&viewid=aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee&viewtype=1039",
            plan.RelativeUrl);
        Assert.AreEqual("[data-id='data-set-body-container']", plan.ReadySelector);
        Assert.AreEqual(PagePlan.CommandBarSelector, plan.ElementSelector);
        Assert.IsNull(plan.TabSelector);
    }

    [TestMethod]
    public void View_WithoutId_UsesTheDefaultView()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.View, Table = "dtm5_test" });

        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=entitylist&etn=dtm5_test", plan.RelativeUrl);
        Assert.IsNull(plan.ElementSelector);
    }

    [TestMethod]
    public void Dashboard_WithId_IsASystemDashboard()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Dashboard, DashboardId = Other });

        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=dashboard&id=aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee&type=system", plan.RelativeUrl);
        Assert.AreEqual("[data-id='DashboardView']", plan.ReadySelector);
        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=dashboard", PagePlan.Create(new CaptureTarget { Kind = TargetKind.Dashboard }).RelativeUrl);
    }

    [TestMethod]
    public void WebResource_IsEscaped()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.WebResource, WebResource = "acme_/pages/main.html", CommandBar = true });

        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=webresource&webresourceName=acme_%2Fpages%2Fmain.html", plan.RelativeUrl);
        Assert.AreEqual("[data-id='topBar']", plan.ReadySelector);
        Assert.AreEqual(PagePlan.CommandBarSelector, plan.ElementSelector);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("acme_/../secret.html")]
    [DataRow("/absolute.html")]
    [DataRow("acme_/a b.html")]
    public void WebResource_Invalid_IsRefused(string? name)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(new CaptureTarget { Kind = TargetKind.WebResource, WebResource = name }));

        Assert.AreEqual(BrowserErrorKeys.TargetInvalid, error.Error.Key);
        Assert.AreEqual("webResource", error.Arg("part"));
        Assert.AreEqual(name ?? string.Empty, error.Arg("value"));
    }

    [TestMethod]
    public void CustomPage_HasItsName()
    {
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.CustomPage, PageName = "acme_overview_1a2b3", AppId = Other });

        Assert.AreEqual("main.aspx?forceUCI=1&pagetype=custom&name=acme_overview_1a2b3&appid=aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", plan.RelativeUrl);
        Assert.AreEqual("[data-id='topBar']", plan.ReadySelector);
        Assert.IsNull(plan.ElementSelector);
    }

    [TestMethod]
    public void Page_ParametersAreSortedAndEscaped()
    {
        var parameters = new Dictionary<string, string> { ["pagetype"] = "entitylist", ["etn"] = "a b&c", ["empty"] = null! };
        var plan = PagePlan.Create(new CaptureTarget { Kind = TargetKind.Page, Parameters = parameters });

        Assert.AreEqual("main.aspx?forceUCI=1&empty=&etn=a%20b%26c&pagetype=entitylist", plan.RelativeUrl);
        Assert.AreEqual("[data-id='topBar']", plan.ReadySelector);
    }

    [TestMethod]
    [DataRow("forceUCI")]
    [DataRow("APPID")]
    [DataRow("1page")]
    [DataRow("a=b")]
    public void Page_ReservedOrInvalidParameter_IsRefused(string name)
    {
        var target = new CaptureTarget { Kind = TargetKind.Page, Parameters = new Dictionary<string, string> { ["pagetype"] = "x", [name] = "v" } };

        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(target));

        Assert.AreEqual(BrowserErrorKeys.TargetInvalid, error.Error.Key);
        Assert.AreEqual("parameters", error.Arg("part"));
        Assert.AreEqual(name, error.Arg("value"));
    }

    [TestMethod]
    public void Page_WithoutParameters_IsRefused()
    {
        foreach (var parameters in new[] { null, new Dictionary<string, string>() })
        {
            var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(new CaptureTarget { Kind = TargetKind.Page, Parameters = parameters }));

            Assert.AreEqual("parameters", error.Arg("part"));
        }
    }

    [TestMethod]
    [DataRow("tab")]
    [DataRow("section")]
    [DataRow("control")]
    [DataRow("recordId")]
    [DataRow("formId")]
    public void FormParts_OnOtherKinds_AreRefused(string part)
    {
        var target = new CaptureTarget
        {
            Kind = TargetKind.View,
            Table = "t",
            Tab = part == "tab" ? "x" : null,
            Section = part == "section" ? "x" : null,
            Control = part == "control" ? "x" : null,
            RecordId = part == "recordId" ? Record : null,
            FormId = part == "formId" ? Record : null,
        };

        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(target));

        Assert.AreEqual(BrowserErrorKeys.TargetPartUnsupported, error.Error.Key);
        Assert.AreEqual(part, error.Arg("part"));
        Assert.AreEqual("View", error.Arg("kind"));
    }

    [TestMethod]
    [DataRow(TargetKind.Dashboard)]
    [DataRow(TargetKind.WebResource)]
    [DataRow(TargetKind.CustomPage)]
    public void Table_OnPagesWithoutTable_IsRefused(TargetKind kind)
    {
        var target = new CaptureTarget { Kind = kind, Table = "t", WebResource = "a.html", PageName = "p" };

        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(target));

        Assert.AreEqual("table", error.Arg("part"));
    }

    [TestMethod]
    [DataRow(TargetKind.Form)]
    [DataRow(TargetKind.View)]
    public void Table_Missing_IsNamed(TargetKind kind)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(new CaptureTarget { Kind = kind, Table = "a b" }));

        Assert.AreEqual("table", error.Arg("part"));
        Assert.AreEqual("a b", error.Arg("value"));
    }

    [TestMethod]
    [DataRow("table", null)]
    [DataRow("table", "a'b")]
    [DataRow("table", "a b")]
    [DataRow("table", "")]
    public void Names_Invalid_AreRefused(string part, string? value)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(new CaptureTarget { Kind = TargetKind.Form, Table = value }));

        Assert.AreEqual(part, error.Arg("part"));
    }

    [TestMethod]
    public void CheckName_AllowsNamesIdsAndDots_UpTo128()
    {
        Assert.AreEqual("{0842433e-4048}", PagePlan.CheckName("tab", "{0842433e-4048}"));
        Assert.AreEqual("header_a.b-c", PagePlan.CheckName("control", "header_a.b-c"));
        Assert.AreEqual(new string('a', 128), PagePlan.CheckName("control", new string('a', 128)));
        Assert.ThrowsExactly<D365Exception>(() => PagePlan.CheckName("control", new string('a', 129)));
        Assert.ThrowsExactly<D365Exception>(() => PagePlan.CheckName("control", "x\"]"));
    }

    [TestMethod]
    [DataRow("tab")]
    [DataRow("section")]
    [DataRow("control")]
    [DataRow("pageName")]
    public void PartNames_Invalid_NameThePart(string part)
    {
        var target = part == "pageName"
            ? new CaptureTarget { Kind = TargetKind.CustomPage, PageName = "a'" }
            : new CaptureTarget { Kind = TargetKind.Form, Table = "t", Tab = part == "tab" ? "a'" : "t", Section = part == "section" ? "a'" : null, Control = part == "control" ? "a'" : null };

        var error = Assert.ThrowsExactly<D365Exception>(() => PagePlan.Create(target));

        Assert.AreEqual(part, error.Arg("part"));
        Assert.AreEqual("a'", error.Arg("value"));
    }

    [TestMethod]
    public void Create_Null_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => PagePlan.Create(null!));
}
