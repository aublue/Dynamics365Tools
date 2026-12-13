// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Browser.Capture;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Screenshots;

[TestClass]
public sealed class ScreenshotArgumentsTests
{
    private const string Id1 = "11111111-1111-1111-1111-111111111111";
    private const string Id2 = "22222222-2222-2222-2222-222222222222";
    private const string Id3 = "33333333-3333-3333-3333-333333333333";
    private const string Id4 = "44444444-4444-4444-4444-444444444444";
    private const string Id5 = "55555555-5555-5555-5555-555555555555";

    [TestMethod]
    public void Read_Minimal_UsesTheDefaults()
    {
        var request = Read("""{"target":"dashboard"}""");

        Assert.AreEqual(TargetKind.Dashboard, request.Target.Kind);
        Assert.AreEqual(CaptureScope.Element, request.Scope);
        Assert.AreEqual(1600, request.Width);
        Assert.AreEqual(1000, request.Height);
        Assert.IsNull(request.Language);
        Assert.AreEqual(TimeSpan.FromSeconds(60), request.Timeout);
        Assert.AreEqual(0, request.Mask.Count);
        Assert.IsTrue(request.HideNotifications);
        Assert.AreEqual(800_000, request.PreviewBytes);
        Assert.AreEqual(new CaptureTarget { Kind = TargetKind.Dashboard }, request.Target);
        Assert.AreEqual((1600, 1000, 60), (ScreenshotArguments.DefaultWidth, ScreenshotArguments.DefaultHeight, ScreenshotArguments.DefaultTimeout));
    }

    [TestMethod]
    public void Read_Everything_IsTakenOver()
    {
        var request = ScreenshotArguments.Read(
            new ToolArguments(Fixtures.Args($$"""
            {
              "target":"form","table":"account","id":"{{Id1}}","formId":"{{Id2}}","viewId":"{{Id3}}","dashboardId":"{{Id4}}","appId":"{{Id5}}",
              "webResource":"a.html","pageName":"p","parameters":{"b":"2","a":"1"},"tab":"t","section":"s","control":"c","commandBar":true,
              "scope":"fullPage","width":1280,"height":720,"language":1031,"timeoutSeconds":30,"mask":["name","revenue"],"showNotifications":true
            }
            """)),
            Fixtures.Settings() with { ScreenshotBudget = 123_456 });

        var target = request.Target;
        Assert.AreEqual(TargetKind.Form, target.Kind);
        Assert.AreEqual("account", target.Table);
        Assert.AreEqual((Guid.Parse(Id1), Guid.Parse(Id2), Guid.Parse(Id3), Guid.Parse(Id4), Guid.Parse(Id5)), (target.RecordId!.Value, target.FormId!.Value, target.ViewId!.Value, target.DashboardId!.Value, target.AppId!.Value));
        Assert.AreEqual(("a.html", "p", "t", "s", "c", true), (target.WebResource, target.PageName, target.Tab, target.Section, target.Control, target.CommandBar));
        CollectionAssert.AreEquivalent(new[] { "a=1", "b=2" }, target.Parameters!.Select(pair => pair.Key + "=" + pair.Value).ToArray());
        Assert.AreEqual(CaptureScope.FullPage, request.Scope);
        Assert.AreEqual((1280, 720, 1031), (request.Width, request.Height, request.Language!.Value));
        Assert.AreEqual(TimeSpan.FromSeconds(30), request.Timeout);
        CollectionAssert.AreEqual(new[] { "name", "revenue" }, request.Mask.ToArray());
        Assert.IsFalse(request.HideNotifications);
        Assert.AreEqual(123_456, request.PreviewBytes);
    }

    [TestMethod]
    [DataRow("form", TargetKind.Form)]
    [DataRow("view", TargetKind.View)]
    [DataRow("dashboard", TargetKind.Dashboard)]
    [DataRow("webResource", TargetKind.WebResource)]
    [DataRow("customPage", TargetKind.CustomPage)]
    [DataRow("page", TargetKind.Page)]
    public void Read_Targets_AreMapped(string text, TargetKind kind) =>
        Assert.AreEqual(kind, Read("{\"target\":\"" + text + "\"}").Target.Kind);

    [TestMethod]
    [DataRow("element", CaptureScope.Element)]
    [DataRow("viewport", CaptureScope.Viewport)]
    [DataRow("fullPage", CaptureScope.FullPage)]
    public void Read_Scopes_AreMapped(string text, CaptureScope scope) =>
        Assert.AreEqual(scope, Read("{\"target\":\"form\",\"scope\":\"" + text + "\"}").Scope);

    [TestMethod]
    [DataRow("width", 640)]
    [DataRow("width", 3840)]
    [DataRow("height", 480)]
    [DataRow("height", 2160)]
    [DataRow("timeoutSeconds", 5)]
    [DataRow("timeoutSeconds", 300)]
    public void Read_Bounds_AreAccepted(string name, int value)
    {
        var request = Read("{\"target\":\"form\",\"" + name + "\":" + value + "}");

        Assert.AreEqual(value, name switch
        {
            "width" => request.Width,
            "height" => request.Height,
            _ => (int)request.Timeout.TotalSeconds,
        });
    }

    [TestMethod]
    [DataRow("""{"target":"Form"}""", "target")]
    [DataRow("""{"target":"form","scope":"page"}""", "scope")]
    [DataRow("""{"target":"form","width":639}""", "width")]
    [DataRow("""{"target":"form","width":3841}""", "width")]
    [DataRow("""{"target":"form","height":479}""", "height")]
    [DataRow("""{"target":"form","height":2161}""", "height")]
    [DataRow("""{"target":"form","timeoutSeconds":4}""", "timeoutSeconds")]
    [DataRow("""{"target":"form","timeoutSeconds":301}""", "timeoutSeconds")]
    [DataRow("""{"target":"page","parameters":{"a":1}}""", "parameters")]
    [DataRow("""{"target":"form","id":"x"}""", "id")]
    [DataRow("""{"target":"form","formId":"x"}""", "formId")]
    [DataRow("""{"target":"form","viewId":"x"}""", "viewId")]
    [DataRow("""{"target":"form","dashboardId":"x"}""", "dashboardId")]
    [DataRow("""{"target":"form","appId":"x"}""", "appId")]
    public void Read_InvalidValues_NameTheArgument(string json, string argument)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Read(json));

        Assert.AreEqual("mcp.tool.argumentInvalid", error.ErrorCode);
        Assert.IsTrue(error.Error.Arguments.TryGetValue("argument", out var name));
        Assert.AreEqual(argument, name);
    }

    [TestMethod]
    public void Read_WithoutTarget_IsMissing() =>
        Assert.AreEqual("mcp.tool.argumentMissing", Assert.ThrowsExactly<D365Exception>(() => Read("{}")).ErrorCode);

    private static CaptureRequest Read(string json) => ScreenshotArguments.Read(new ToolArguments(Fixtures.Args(json)), Fixtures.Settings());
}

[TestClass]
public sealed class ScreenshotNamesTests
{
    private static readonly Guid Id = Guid.Parse("abcdef01-2345-6789-abcd-ef0123456789");

    [TestMethod]
    [DataRow("a")]
    [DataRow("0")]
    [DataRow("form-account_main-1")]
    public void Check_ValidNames_AreKept(string name) => Assert.AreEqual(name, ScreenshotNames.Check(name));

    [TestMethod]
    [DataRow("")]
    [DataRow("-a")]
    [DataRow("_a")]
    [DataRow("A")]
    [DataRow("a.png")]
    [DataRow("a/b")]
    [DataRow("..")]
    public void Check_InvalidNames_AreRefused(string name)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => ScreenshotNames.Check(name));

        Assert.AreEqual("mcp.tool.argumentInvalid", error.ErrorCode);
        Assert.IsTrue(error.Error.Arguments.TryGetValue("argument", out var argument));
        Assert.AreEqual("name", argument);
    }

    [TestMethod]
    public void Check_Length_IsAtMostOneHundred()
    {
        Assert.AreEqual(100, ScreenshotNames.MaxLength);
        Assert.AreEqual(new string('a', 100), ScreenshotNames.Check(new string('a', 100)));
        Assert.ThrowsExactly<D365Exception>(() => ScreenshotNames.Check(new string('a', 101)));
    }

    [TestMethod]
    public void Derive_Form_NamesEveryPart()
    {
        var request = Request(new CaptureTarget
        {
            Kind = TargetKind.Form,
            Table = "Account",
            FormId = Id,
            RecordId = Id,
            Tab = "General",
            Section = "{Info}",
            CommandBar = true,
        }) with { Language = 1031, Width = 1280, Scope = CaptureScope.FullPage };

        Assert.AreEqual(
            "form-account-abcdef01-record-abcdef01-tab-general-section-info-command-bar-full-page-1031-1280x1000",
            ScreenshotNames.Derive(request));
        Assert.AreEqual("form-t-new-control-header_name", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Form, Table = "t", Control = "header_name" })));
    }

    [TestMethod]
    public void Derive_NewForm_AndOtherKinds()
    {
        Assert.AreEqual("form-account-new", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Form, Table = "account" })));
        Assert.AreEqual("view-account-abcdef01-viewport", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.View, Table = "account", ViewId = Id, RecordId = Id }) with { Scope = CaptureScope.Viewport }));
        Assert.AreEqual("dashboard-abcdef01-1600x900", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Dashboard, DashboardId = Id }) with { Height = 900 }));
        Assert.AreEqual("web-resource-acme_-pages-main-html", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.WebResource, WebResource = "acme_/pages/main.html" })));
        Assert.AreEqual("custom-page-acme_overview", ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.CustomPage, PageName = "acme_overview" })));
    }

    [TestMethod]
    public void Derive_PageParameters_AreHashedInOrder()
    {
        var first = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Page, Parameters = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" } }));
        var second = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Page, Parameters = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" } }));

        // SHA-256 of "a=1&b=2", first eight hex digits.
        Assert.AreEqual("page-" + Sha("a=1&b=2"), first);
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Derive_LongName_IsShortenedWithAHash()
    {
        var control = new string('c', 120);
        var full = "form-account-new-control-" + control;

        var name = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Form, Table = "account", Control = control }));

        Assert.AreEqual(100, name.Length);
        Assert.AreEqual(full[..91] + "-" + Sha(full), name);
        Assert.AreEqual(name, ScreenshotNames.Check(name));
    }

    [TestMethod]
    public void Derive_TrailingDashBeforeTheHash_IsRemoved()
    {
        var control = new string('c', 65) + "-" + new string('d', 40);
        var full = "form-account-new-control-" + control;

        var name = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Form, Table = "account", Control = control }));

        Assert.AreEqual(full[..90] + "-" + Sha(full), name);
    }

    [TestMethod]
    public void Derive_OneHundredCharacters_StayUnchanged()
    {
        var control = new string('c', 75);

        var name = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.Form, Table = "account", Control = control }));

        Assert.AreEqual("form-account-new-control-" + control, name);
        Assert.AreEqual(100, name.Length);
    }

    [TestMethod]
    public void Derive_OddCharacters_BecomeSingleDashes()
    {
        var name = ScreenshotNames.Derive(Request(new CaptureTarget { Kind = TargetKind.CustomPage, PageName = "--A  b..c--" }));

        Assert.AreEqual("custom-page-a-b-c", name);
    }

    private static string Sha(string text) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..8];

    private static CaptureRequest Request(CaptureTarget target) => new() { Target = target };
}
