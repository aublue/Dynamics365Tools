// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class DeletionTests
{
    private readonly ConfigDataService _data = new();

    private static string List(params string[] entries) => "{ \"formatVersion\": 1, \"deletions\": [" + string.Join(",", entries) + "] }";

    private static string Entry(string table, Guid id, string? action = null) =>
        $"{{ \"table\": \"{table}\", \"id\": \"{id}\"" + (action is null ? string.Empty : $", \"action\": \"{action}\"") + ", \"note\": \"test\" }";

    private static Workspace Without(params Guid[] ids) => new(data: Edit.Golden(document => ids.ToList().ForEach(id => Edit.Remove(document, id))));

    private static string[] Lines(ImportResult result) => result.Changes.Select(change => change.ToString()).ToArray();

    [TestMethod]
    public async Task Deactivations_AndDeletions_RunAfterEverythingElse_AndOnlyOnce()
    {
        using var workspace = Without(Acme.Root, Acme.Second, Acme.South);
        workspace.Write(
            "deletions.json",
            List(Entry("acme_setting", Acme.Second), Entry("acme_category", Acme.Root), Entry("acme_region", Acme.South), Entry("acme_region", Acme.South, "delete")));
        var service = Acme.Seeded();

        var first = await _data.ImportAsync(service, new ImportRequest(workspace.Source, true, 100), CancellationToken.None);
        var second = await _data.ImportAsync(service, new ImportRequest(workspace.Source, true, 100), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "disassociate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000002",
                "deactivate acme_category 10000000-0000-0000-0000-000000000001",
                "deactivate acme_setting 20000000-0000-0000-0000-000000000002",
                "delete acme_region 30000000-0000-0000-0000-000000000002",
            },
            Lines(first));
        CollectionAssert.AreEqual(
            new[] { "Disassociate acme_setting_region acme_setting->acme_region", "Update acme_category statecode", "Update acme_setting statecode", "Delete acme_region" },
            Sent.Lines(service).ToArray());
        Assert.AreEqual(1, Acme.Row(service, "acme_setting", Acme.Second).GetAttributeValue<OptionSetValue>("statecode").Value);
        Assert.AreEqual(1, service.Rows("acme_region").Count);
        Assert.AreEqual(0, first.Extras.Count, "listed records are no extras");
        Assert.AreEqual(0, second.Changes.Count);
        Assert.AreEqual(0, second.Extras.Count);
    }

    [TestMethod]
    public async Task DeletesRun_DependentTablesFirst_AndInactiveRecordsStay()
    {
        using var workspace = Without(Acme.Child, Acme.Second, Acme.North, Acme.South);
        workspace.Write(
            "deletions.json",
            List(
                Entry("acme_region", Acme.South),
                Entry("acme_region", Acme.North),
                Entry("acme_category", Acme.Child, "delete"),
                Entry("acme_setting", Acme.Second, "delete"),
                Entry("acme_category", Guid.NewGuid())));
        var service = Acme.Seeded();

        var result = await _data.ImportAsync(service, new ImportRequest(workspace.Source, false, 100), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "disassociate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000001",
                "disassociate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000002",
                "delete acme_setting 20000000-0000-0000-0000-000000000002",
                "delete acme_category 10000000-0000-0000-0000-000000000002",
                "delete acme_region 30000000-0000-0000-0000-000000000001",
                "delete acme_region 30000000-0000-0000-0000-000000000002",
            },
            Lines(result));
    }

    [TestMethod]
    public async Task RecordsWithoutAState_AreDeactivated()
    {
        var bare = Guid.Parse("20000000-0000-0000-0000-000000000009");
        using var workspace = Workspace.Golden();
        workspace.Write("deletions.json", List(Entry("acme_setting", bare)));
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_setting", bare) { ["acme_name"] = "Bare" });

        var result = await _data.ImportAsync(service, new ImportRequest(workspace.Source, false, 100), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "deactivate acme_setting 20000000-0000-0000-0000-000000000009" }, Lines(result));
    }

    [TestMethod]
    public async Task InactiveRecords_AreNotDeactivatedAgain()
    {
        using var workspace = Without(Acme.Child);
        workspace.Write("deletions.json", List(Entry("acme_category", Acme.Child, "deactivate")));

        var result = await _data.ImportAsync(Acme.Seeded(), new ImportRequest(workspace.Source, false, 100), CancellationToken.None);

        Assert.AreEqual(0, result.Changes.Count);
    }

    [TestMethod]
    public async Task Export_LeavesListedRecordsOut()
    {
        using var workspace = new Workspace();
        workspace.Write("deletions.json", List(Entry("acme_region", Acme.South, "delete")));

        var result = await _data.ExportAsync(Acme.Seeded(), workspace.Source, CancellationToken.None);

        Assert.AreEqual(1, result.Rows["acme_region"]);
        Assert.IsFalse(workspace.Read("data.xml").Contains("<record id=\"30000000-0000-0000-0000-000000000002\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task RecordsInTheDataAndInTheList_AreConflicts()
    {
        using var byId = Workspace.Golden();
        byId.Write("deletions.json", List(Entry("acme_region", Acme.South)));
        var renamed = Acme.Golden("data.xml").Replace("20000000-0000-0000-0000-000000000002", "20000000-0000-0000-0000-000000000009", StringComparison.Ordinal);
        using var byKey = new Workspace(data: renamed);
        byKey.Write("deletions.json", List(Entry("acme_setting", Acme.Second)));

        var first = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), byId.Source, CancellationToken.None));
        var second = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), byKey.Source, CancellationToken.None));

        Assert.AreEqual("configdata.deletions.conflict", first.ErrorCode);
        Assert.AreEqual("acme_region", first.Arg("table"));
        Assert.AreEqual(Acme.South.ToString(), first.Arg("row"));
        Assert.AreEqual("configdata.deletions.conflict", second.ErrorCode);
    }

    [TestMethod]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": [{ \"table\": \"acme_region\", \"id\": \"30000000-0000-0000-0000-000000000002\", \"action\": \"deactivate\" }] }", "configdata.deletions.notDeactivatable")]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": [{ \"table\": \"acme_missing\", \"id\": \"30000000-0000-0000-0000-000000000002\" }] }", "configdata.deletions.tableUnknown")]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": [{ \"table\": \"acme_region\", \"id\": \"30000000-0000-0000-0000-000000000002\", \"action\": 1 }] }", "configdata.deletions.invalid")]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": [{ \"table\": \"acme_region\" }] }", "configdata.deletions.invalid")]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": [], \"other\": 1 }", "configdata.deletions.invalid")]
    [DataRow("{ \"formatVersion\": 1, \"deletions\": null }", "configdata.deletions.invalid")]
    [DataRow("not json", "configdata.deletions.invalid")]
    public async Task InvalidLists_AreRefused(string text, string code)
    {
        using var workspace = Workspace.Golden();
        workspace.Write("deletions.json", text);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), workspace.Source, CancellationToken.None));

        Assert.AreEqual(code, error.ErrorCode);
    }

    [TestMethod]
    [DataRow("null", "null")]
    [DataRow("{ \"formatVersion\": 2, \"deletions\": [] }", "formatVersion 2")]
    public async Task InvalidLists_NameTheFileAndTheProblem(string text, string detail)
    {
        using var workspace = Workspace.Golden();
        workspace.Write("deletions.json", text);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), workspace.Source, CancellationToken.None));

        Assert.AreEqual("configdata.deletions.invalid", error.ErrorCode);
        Assert.AreEqual(workspace.PathOf("deletions.json"), error.Arg("path"));
        Assert.AreEqual(detail, error.Arg("detail"));
    }

    [TestMethod]
    public async Task ErrorsOfEntries_NameTheTable()
    {
        using var workspace = Workspace.Golden();
        workspace.Write("deletions.json", List(Entry("acme_region", Acme.South, "deactivate")));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), workspace.Source, CancellationToken.None));
        workspace.Write("deletions.json", List(Entry("acme_other", Acme.South)));
        var unknown = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Seeded(), workspace.Source, CancellationToken.None));

        Assert.AreEqual("acme_region", error.Arg("table"));
        Assert.AreEqual("acme_other", unknown.Arg("table"));
    }
}
