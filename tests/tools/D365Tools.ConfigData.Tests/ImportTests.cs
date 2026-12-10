// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class ImportTests
{
    private static readonly Guid East = Guid.Parse("30000000-0000-0000-0000-000000000003");

    private readonly ConfigDataService _data = new();

    private static ImportRequest Request(Workspace workspace, bool apply = true, int batchSize = 100) => new(workspace.Source, apply, batchSize);

    private static string[] Lines(IEnumerable<DataChange> changes) => changes.Select(change => change.ToString()).ToArray();

    [TestMethod]
    public async Task RecordsWithOtherIds_MatchByUpdateCompareValues_AndLookupsAndAssociationsFollow()
    {
        var text = Acme.Golden("data.xml")
            .Replace("10000000-0000-0000-0000-000000000001", "10000000-0000-0000-0000-000000000009", StringComparison.Ordinal)
            .Replace("20000000-0000-0000-0000-000000000001", "20000000-0000-0000-0000-000000000009", StringComparison.Ordinal);
        using var workspace = new Workspace(data: text);
        var service = Acme.Seeded();

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        Assert.AreEqual(0, result.Changes.Count, string.Join("\n", Lines(result.Changes)));
        Assert.AreEqual(0, result.Extras.Count);
        Assert.AreEqual(2, service.Rows("acme_setting").Count);
    }

    [TestMethod]
    public async Task TheIdWins_OverTheUpdateCompareValues()
    {
        using var workspace = new Workspace(data: Edit.Golden(document => Edit.Set(document, Acme.Root, "acme_name", "Base")));
        var service = Acme.Seeded();

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update acme_category 10000000-0000-0000-0000-000000000001 (acme_name)" }, Lines(result.Changes));
        Assert.AreEqual("Base", Acme.Row(service, "acme_category", Acme.Root).GetAttributeValue<string>("acme_name"));
    }

    [TestMethod]
    public async Task ChangedFields_AreUpdatedAlone_AndMissingFieldsAreCleared()
    {
        using var workspace = new Workspace(data: Edit.Golden(document =>
        {
            Edit.Set(document, Acme.First, "acme_kind", "3");
            Edit.Field(document, Acme.First, "acme_value")!.Remove();
            Edit.Set(document, Acme.First, "statecode", "1");
            Edit.Set(document, Acme.First, "statuscode", "2");
        }));
        var service = Acme.Seeded();

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update acme_setting 20000000-0000-0000-0000-000000000001 (acme_kind, acme_value, statecode, statuscode)" }, Lines(result.Changes));
        CollectionAssert.AreEqual(new[] { "Update acme_setting acme_kind,acme_value,statecode,statuscode" }, Sent.Lines(service).ToArray());
        var row = Acme.Row(service, "acme_setting", Acme.First);
        Assert.IsNull(row.GetAttributeValue<string>("acme_value"));
        Assert.AreEqual(3, row.GetAttributeValue<OptionSetValue>("acme_kind").Value);
        Assert.AreEqual(1, row.GetAttributeValue<OptionSetValue>("statecode").Value);
    }

    [TestMethod]
    public async Task ChangesOfDeferredLookupsAlone_RunInTheSecondPass()
    {
        using var workspace = new Workspace(data: Edit.Golden(document => Edit.Field(document, Acme.Root, "acme_defaultsettingid")!.Remove()));
        var service = Acme.Seeded();

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update acme_category 10000000-0000-0000-0000-000000000001 (acme_defaultsettingid)" }, Lines(result.Changes));
        CollectionAssert.AreEqual(new[] { "Update acme_category acme_defaultsettingid" }, Sent.Lines(service).ToArray());
        Assert.IsNull(Acme.Row(service, "acme_category", Acme.Root).GetAttributeValue<EntityReference>("acme_defaultsettingid"));
    }

    [TestMethod]
    public async Task EnvironmentRecordsWithEmptyUpdateCompareFields_MatchNothing()
    {
        var blank = Guid.Parse("20000000-0000-0000-0000-000000000009");
        using var workspace = Workspace.Golden();
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_setting", blank) { ["acme_name"] = "Feature.A" }, new Entity("acme_setting", Guid.Parse("20000000-0000-0000-0000-000000000008")) { ["acme_name"] = "Feature.A" });

        var result = await _data.ImportAsync(service, Request(workspace, apply: false), CancellationToken.None);

        Assert.AreEqual(0, result.Changes.Count);
        CollectionAssert.AreEqual(
            new[] { "extra acme_setting 20000000-0000-0000-0000-000000000008", "extra acme_setting 20000000-0000-0000-0000-000000000009" },
            Lines(result.Extras),
            "extras are listed by id");
    }

    [TestMethod]
    public async Task ValuesWrittenByOtherTools_CompareByMeaning()
    {
        using var workspace = new Workspace(data: Edit.Golden(document =>
        {
            Edit.Set(document, Acme.First, "acme_amount", "12.5000000000");
            Edit.Set(document, Acme.First, "acme_enabled", "true");
            Edit.Set(document, Acme.First, "acme_changedon", "2026-02-01T13:14:15Z");
            Edit.Set(document, Acme.First, "acme_tags", "[3,1]");
            Edit.Set(document, Acme.First, "acme_externalid", "0F8FAD5B-D9CB-469F-A165-70867728950E");
        }));

        var result = await _data.ImportAsync(Acme.Seeded(), Request(workspace), CancellationToken.None);

        Assert.AreEqual(0, result.Changes.Count, string.Join("\n", Lines(result.Changes)));
    }

    [TestMethod]
    public async Task RecordsOnlyInTheEnvironment_AreExtras_AndKept()
    {
        using var workspace = Workspace.Golden();
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_region", East) { ["acme_name"] = "East" });

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);
        var diff = await _data.DiffAsync(service, workspace.Source, CancellationToken.None);

        Assert.AreEqual(0, result.Changes.Count);
        CollectionAssert.AreEqual(new[] { "extra acme_region 30000000-0000-0000-0000-000000000003" }, Lines(result.Extras));
        CollectionAssert.AreEqual(new[] { "extra acme_region 30000000-0000-0000-0000-000000000003" }, Lines(diff.Differences));
        Assert.AreEqual(3, service.Rows("acme_region").Count);
    }

    [TestMethod]
    public async Task TheSchemaFilter_LimitsTheScope_ForExtrasAndExport()
    {
        var schema = Acme.Golden("data_schema.xml").Replace(
            "<relationships />\n  </entity>\n</entities>",
            "<relationships />\n    <filter>&lt;filter&gt;&lt;condition attribute=\"acme_name\" operator=\"ne\" value=\"East\" /&gt;&lt;/filter&gt;</filter>\n  </entity>\n</entities>",
            StringComparison.Ordinal);
        using var workspace = new Workspace(schema, Acme.Golden("data.xml"));
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_region", East) { ["acme_name"] = "East" });

        var result = await _data.ImportAsync(service, Request(workspace, apply: false), CancellationToken.None);
        var exported = await _data.ExportAsync(service, workspace.Source, CancellationToken.None);

        StringAssert.Contains(schema, "<filter>", StringComparison.Ordinal);
        Assert.AreEqual(0, result.Extras.Count);
        Assert.IsFalse(exported.Changed);
        Assert.AreEqual(2, exported.Rows["acme_region"]);
    }

    [TestMethod]
    public async Task DuplicateUpdateCompareValues_InTheEnvironmentAlone_AreErrors()
    {
        using var workspace = Workspace.Golden();
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_setting", Guid.Parse("20000000-0000-0000-0000-000000000009")) { ["acme_name"] = "Feature.A", ["acme_categoryid"] = new EntityReference("acme_category", Acme.Root) });

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(service, workspace.Source, CancellationToken.None));

        Assert.AreEqual("configdata.data.duplicateKey", error.ErrorCode);
        Assert.AreEqual("acme_setting", error.Arg("table"));
        Assert.AreEqual("acme_categoryid=acme_category:10000000-0000-0000-0000-000000000001, acme_name=Feature.A", error.Arg("key"));
    }

    [TestMethod]
    public async Task AssociationsOfDataRecords_FollowTheFile()
    {
        using var workspace = new Workspace(data: Edit.Golden(document =>
            document.Descendants("targetid").First(target => target.Value == Acme.South.ToString()).Remove()));
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_region", East) { ["acme_name"] = "East" });
        service.Associate("acme_region", East, new Relationship("acme_setting_region"), [new EntityReference("acme_setting", Acme.Second)]);

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(
            new[]
            {
                "disassociate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000002",
                "disassociate acme_setting_region 20000000-0000-0000-0000-000000000002 -> 30000000-0000-0000-0000-000000000003",
            },
            Lines(result.Changes));
        CollectionAssert.AreEqual(new[] { Acme.North }, Acme.Regions(service, Acme.First));
    }

    [TestMethod]
    public async Task LookupsToTablesOutsideTheData_KeepTheirId()
    {
        var other = Guid.Parse("40000000-0000-0000-0000-000000000009");
        using var workspace = new Workspace(data: Edit.Golden(document => Edit.Set(document, Acme.First, "acme_teamid", other.ToString())));
        var service = Acme.Seeded();
        service.Seed(new Entity("team", other) { ["name"] = "Other" });

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update acme_setting 20000000-0000-0000-0000-000000000001 (acme_teamid)" }, Lines(result.Changes));
        Assert.AreEqual(other, Acme.Row(service, "acme_setting", Acme.First).GetAttributeValue<EntityReference>("acme_teamid").Id);
    }

    [TestMethod]
    [DataRow("acme_parentcategoryid", "acme_category")]
    [DataRow("acme_setting_region", "acme_setting")]
    public async Task LookupsAndAssociations_ToRecordsNeitherSideHas_AreErrors(string column, string table)
    {
        var unknown = Guid.Parse("90000000-0000-0000-0000-000000000009");
        using var workspace = new Workspace(data: Edit.Golden(document =>
        {
            if (column == "acme_parentcategoryid")
            {
                Edit.Set(document, Acme.Child, column, unknown.ToString());
                return;
            }

            document.Descendants("m2mrelationship").First().SetAttributeValue("sourceid", unknown.ToString());
        }));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ImportAsync(Acme.Service(), Request(workspace, apply: false), CancellationToken.None));

        Assert.AreEqual("configdata.data.unresolvedLookup", error.ErrorCode);
        Assert.AreEqual(table, error.Arg("table"));
        Assert.AreEqual(column, error.Arg("column"));
        Assert.AreEqual(column == "acme_parentcategoryid" ? Acme.Child.ToString() : unknown.ToString(), error.Arg("row"));
    }

    [TestMethod]
    public async Task AssociationTargets_InTheEnvironmentOnly_AreUsed()
    {
        using var workspace = new Workspace(data: Edit.Golden(document => document.Descendants("targetids").First().Add(new System.Xml.Linq.XElement("targetid", East.ToString()))));
        var service = Acme.Seeded();
        service.Seed(new Entity("acme_region", East) { ["acme_name"] = "East" });

        var result = await _data.ImportAsync(service, Request(workspace), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "associate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000003" }, Lines(result.Changes));
        CollectionAssert.AreEqual(new[] { "extra acme_region 30000000-0000-0000-0000-000000000003" }, Lines(result.Extras), "referenced records stay extras");
    }

    [TestMethod]
    public async Task DuplicateUpdateCompareValues_AreErrors_InTheFileAndInTheEnvironment()
    {
        using var file = new Workspace(data: Edit.Golden(document => Edit.Set(document, Acme.Second, "acme_categoryid", Acme.Root.ToString())));
        var environment = Acme.Seeded();
        environment.Seed(new Entity("acme_setting", Guid.NewGuid()) { ["acme_name"] = "Feature.A", ["acme_categoryid"] = new EntityReference("acme_category", Acme.Root) });

        var inFile = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ImportAsync(Acme.Seeded(), Request(file, apply: false), CancellationToken.None));
        var inEnvironment = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(environment, file.Source, CancellationToken.None));

        Assert.AreEqual("configdata.data.duplicateKey", inFile.ErrorCode);
        Assert.AreEqual("acme_setting", inFile.Arg("table"));
        Assert.AreEqual("acme_categoryid=acme_category:10000000-0000-0000-0000-000000000001, acme_name=Feature.A", inFile.Arg("key"));
        Assert.AreEqual("configdata.data.duplicateKey", inEnvironment.ErrorCode);
    }

    [TestMethod]
    public async Task BatchSizes_OutOfRange_AreRefused()
    {
        using var workspace = Workspace.Golden();

        foreach (var size in new[] { 0, 1001 })
        {
            var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ImportAsync(Acme.Service(), Request(workspace, batchSize: size), CancellationToken.None));
            Assert.AreEqual("configdata.import.batchSizeInvalid", error.ErrorCode);
            Assert.AreEqual(size, error.Arg("size"));
        }

        var single = Acme.Service();
        var whole = Acme.Service();
        Assert.AreEqual(11, (await _data.ImportAsync(single, Request(workspace, batchSize: 1), CancellationToken.None)).Batches);
        Assert.AreEqual(1, (await _data.ImportAsync(whole, Request(workspace, batchSize: 1000), CancellationToken.None)).Batches);
        Assert.IsTrue(Sent.Batches(whole).All(batch => batch.Settings is { ContinueOnError: false, ReturnResponses: false }));
    }

    [TestMethod]
    public async Task AFailingRequest_StopsTheImport_WithItsNumberAndMessage()
    {
        using var workspace = Workspace.Golden();
        var target = Acme.Service();
        target.RegisterRequestHandler("Associate", _ => throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { Message = "denied" }, new FaultReason("denied")));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ImportAsync(target, Request(workspace, batchSize: 3), CancellationToken.None));

        Assert.AreEqual("configdata.import.requestFailed", error.ErrorCode);
        Assert.AreEqual(9, error.Arg("index"));
        Assert.AreEqual("denied", error.Arg("message"));
        Assert.AreEqual(3, target.Diagnostics.RoundtripsOf("ExecuteMultiple"));
    }

    [TestMethod]
    public async Task TheLock_IsTakenOnlyWhenSomethingIsWritten_AndReleased()
    {
        using var workspace = Workspace.Golden();
        var service = Acme.Service();
        var events = new List<string>();
        Func<CancellationToken, Task<IAsyncDisposable>> acquire = _ =>
        {
            events.Add("acquire:" + service.Diagnostics.RoundtripsOf("ExecuteMultiple"));
            return Task.FromResult<IAsyncDisposable>(new Lease(() => events.Add("release:" + service.Diagnostics.RoundtripsOf("ExecuteMultiple"))));
        };

        await _data.ImportAsync(service, Request(workspace) with { AcquireLock = acquire }, CancellationToken.None);
        await _data.ImportAsync(service, Request(workspace) with { AcquireLock = acquire }, CancellationToken.None);
        await _data.ImportAsync(Acme.Service(), Request(workspace, apply: false) with { AcquireLock = acquire }, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "acquire:0", "release:1" }, events);
    }

    [TestMethod]
    public async Task NullRequests_AreRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _data.ImportAsync(Acme.Service(), null!, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _data.DiffAsync(Acme.Service(), null!, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _data.ExportAsync(Acme.Service(), null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => _data.Convert(null!, "x"));
    }

    private sealed class Lease(Action release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            release();
            return ValueTask.CompletedTask;
        }
    }
}
