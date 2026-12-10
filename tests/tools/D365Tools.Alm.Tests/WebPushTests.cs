// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Push;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class WebPushTests
{
    private static readonly Guid _a = Guid.Parse("aaaaaaaa-1111-0000-0000-000000000000");
    private static readonly Guid _b = Guid.Parse("bbbbbbbb-1111-0000-0000-000000000000");

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static Entity Remote(Guid id, string name, string content) =>
        new("webresource", id) { ["name"] = name, ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(content)) };

    private static WebPushRequest Build(AlmHarness harness, bool dryRun = false)
    {
        harness.Dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"acme_/b.js\"},{\"webResourceName\":\"acme_/a.js\"}]}");
        harness.Dir.Write("dist/acme_/a.js", "new-a");
        harness.Dir.Write("dist/acme_/b.js", "same-b");
        return new WebPushRequest(harness.Dir.Combine("dist"), AlmHarness.Lock(), dryRun);
    }

    [TestMethod]
    public async Task Push_UploadsAndPublishesOnlyChangedWebResources_UnderTheLock()
    {
        using var harness = new AlmHarness();
        var request = Build(harness);
        harness.Service.Answer("webresource", Remote(_a, "ACME_/a.js", "old-a"), Remote(_b, "acme_/b.js", "same-b"));
        string? holder = null;
        harness.Service.When(service => service.UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>())).Do(_ => holder = harness.Holder()?.Owner);

        var result = await harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None);

        CollectionAssert.AreEqual(
            new[] { new WebResourceState("acme_/a.js", Hash("new-a"), Hash("old-a")), new WebResourceState("acme_/b.js", Hash("same-b"), Hash("same-b")) },
            result.WebResources.ToArray());
        CollectionAssert.AreEqual(new[] { "acme_/a.js" }, result.Changed.ToArray());
        Assert.IsTrue(result.Applied);
        await harness.Service.Received(1).UpdateAsync(
            Arg.Is<Entity>(entity => entity.LogicalName == "webresource" && entity.Id == _a && (string)entity["content"] == Convert.ToBase64String(Encoding.UTF8.GetBytes("new-a")) && entity.Attributes.Count == 1),
            Arg.Any<CancellationToken>());
        var publish = harness.Service.Executed<PublishXmlRequest>().Single();
        Assert.AreEqual("<importexportxml><webresources><webresource>{aaaaaaaa-1111-0000-0000-000000000000}</webresource></webresources></importexportxml>", publish.ParameterXml);
        Assert.AreEqual("agent-a", holder);
        Assert.IsNull(harness.Holder());
        var query = harness.Service.Queries("webresource").Single();
        CollectionAssert.AreEqual(new[] { "name", "content" }, query.ColumnSet.Columns);
        Assert.AreEqual(ConditionOperator.In, query.Condition("name").Operator);
        CollectionAssert.AreEqual(new object[] { "acme_/a.js", "acme_/b.js" }, query.Condition("name").Values);
    }

    [TestMethod]
    public async Task Push_DryRun_ComparesOnly()
    {
        using var harness = new AlmHarness();
        var request = Build(harness, dryRun: true);
        harness.Service.Answer("webresource", Remote(_a, "acme_/a.js", "old-a"), Remote(_b, "acme_/b.js", "same-b"));

        var result = await harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "acme_/a.js" }, result.Changed.ToArray());
        Assert.IsFalse(result.Applied);
        await harness.Service.DidNotReceive().UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>());
        harness.Locks.DidNotReceive().Create(Arg.Any<Microsoft.PowerPlatform.Dataverse.Client.IOrganizationServiceAsync2>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task Push_NothingChanged_TakesNoLockAndPublishesNothing()
    {
        using var harness = new AlmHarness();
        var request = Build(harness);
        harness.Dir.Write("dist/acme_/a.js", "old-a");
        harness.Service.Answer("webresource", Remote(_a, "acme_/a.js", "old-a"), Remote(_b, "acme_/b.js", "same-b"));

        var result = await harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None);

        Assert.AreEqual(0, result.Changed.Count);
        Assert.IsFalse(result.Applied);
        Assert.AreEqual(0, harness.Service.Executed<PublishXmlRequest>().Count);
        harness.Locks.DidNotReceive().Create(Arg.Any<Microsoft.PowerPlatform.Dataverse.Client.IOrganizationServiceAsync2>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task Push_WebResourceMissingInDev_FailsWithoutUploading()
    {
        using var harness = new AlmHarness();
        var request = Build(harness);
        harness.Service.Answer("webresource", Remote(_b, "acme_/b.js", "x"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("alm.push.webResourceMissing", error.ErrorCode);
        Assert.AreEqual("acme_/a.js", error.Argument("names"));
        await harness.Service.DidNotReceive().UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Push_SeveralMissing_ListsThemAll()
    {
        using var harness = new AlmHarness();
        var request = Build(harness);
        harness.Service.Answer("webresource");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("acme_/a.js, acme_/b.js", error.Argument("names"));
    }

    [TestMethod]
    public async Task Push_RemoteWithoutContent_CountsAsChanged()
    {
        using var harness = new AlmHarness();
        var request = Build(harness, dryRun: true);
        harness.Service.Answer("webresource", new Entity("webresource", _a) { ["name"] = "acme_/a.js" }, Remote(_b, "acme_/b.js", "same-b"));

        var result = await harness.Alm.PushWebAsync(harness.Service, request, CancellationToken.None);

        Assert.AreEqual(Hash(string.Empty), result.WebResources[0].RemoteHash);
        CollectionAssert.AreEqual(new[] { "acme_/a.js" }, result.Changed.ToArray());
    }

    [TestMethod]
    public async Task Push_EmptySummary_QueriesNothing()
    {
        using var harness = new AlmHarness();
        harness.Dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[]}");

        var result = await harness.Alm.PushWebAsync(harness.Service, new WebPushRequest(harness.Dir.Combine("dist"), AlmHarness.Lock(), false), CancellationToken.None);

        Assert.AreEqual(0, result.WebResources.Count);
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public void PublishXml_ListsEveryIdInBraces() =>
        Assert.AreEqual(
            "<importexportxml><webresources><webresource>{aaaaaaaa-1111-0000-0000-000000000000}</webresource><webresource>{bbbbbbbb-1111-0000-0000-000000000000}</webresource></webresources></importexportxml>",
            WebResourcePush.PublishXml([_a, _b]));

    [TestMethod]
    public void State_IsCurrent_OnlyWithEqualHashes()
    {
        Assert.IsTrue(new WebResourceState("a", "1", "1").IsCurrent);
        Assert.IsFalse(new WebResourceState("a", "1", "2").IsCurrent);
        Assert.IsFalse(new WebResourceState("a", "1", null).IsCurrent);
    }
}
