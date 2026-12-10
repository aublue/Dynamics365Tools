// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Files;
using D365Tools.ConfigData.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class GoldenTests
{
    private readonly ConfigDataService _data = new();

    private static ImportRequest Import(DataSource source, bool apply = true, int batchSize = 100) => new(source, apply, batchSize);

    [TestMethod]
    public async Task Export_WritesTheGoldenDataFile_AndLeavesTheSchema()
    {
        using var workspace = new Workspace();
        var schema = workspace.Read("data_schema.xml");

        var result = await _data.ExportAsync(Acme.Seeded(), workspace.Source, CancellationToken.None);

        Assert.AreEqual(Acme.Golden("data.xml"), workspace.Read("data.xml"));
        Assert.AreEqual(schema, workspace.Read("data_schema.xml"));
        Assert.IsTrue(result.Changed);
        Assert.AreEqual("acme_category=2, acme_region=2, acme_setting=2", string.Join(", ", result.Rows.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")));
        Assert.IsFalse((await _data.ExportAsync(Acme.Seeded(), workspace.Source, CancellationToken.None)).Changed, "a second export changes nothing");
    }

    [TestMethod]
    public async Task Import_IntoAnEmptyEnvironment_ThenExport_GivesTheGoldenFile()
    {
        using var workspace = Workspace.Golden();
        var target = Acme.Service();

        var result = await _data.ImportAsync(target, Import(workspace.Source, batchSize: 4), CancellationToken.None);
        using var copy = new Workspace();
        await _data.ExportAsync(target, copy.Source, CancellationToken.None);

        Assert.IsTrue(result.Applied);
        Assert.AreEqual(3, result.Batches);
        Assert.AreEqual(Acme.Golden("data.xml"), copy.Read("data.xml"));
        CollectionAssert.AreEqual(new[] { 4, 4, 3 }, Sent.Batches(target).Select(batch => batch.Requests.Count).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "Create acme_region acme_code,acme_name",
                "Create acme_region acme_name",
                "Create acme_category acme_name,acme_sortorder,statecode,statuscode",
                "Create acme_category acme_name",
                "Create acme_setting acme_amount,acme_big,acme_categoryid,acme_changedon,acme_enabled,acme_externalid,acme_factor,acme_kind,acme_name,acme_ratio,acme_tags,acme_teamid,acme_value,statecode,statuscode",
                "Create acme_setting acme_categoryid,acme_enabled,acme_name,statecode,statuscode",
                "Update acme_category acme_defaultsettingid",
                "Update acme_category acme_parentcategoryid,statecode,statuscode",
                "Associate acme_setting_region acme_setting->acme_region",
                "Associate acme_setting_region acme_setting->acme_region",
                "Associate acme_setting_region acme_setting->acme_region",
            },
            Sent.Lines(target).ToArray());
    }

    [TestMethod]
    public async Task SecondImport_PlansNothing_AndDiffIsEmpty()
    {
        using var workspace = Workspace.Golden();
        var service = Acme.Seeded();

        var plan = await _data.ImportAsync(service, Import(workspace.Source), CancellationToken.None);
        var diff = await _data.DiffAsync(service, workspace.Source, CancellationToken.None);

        Assert.AreEqual(0, plan.Changes.Count);
        Assert.AreEqual(0, plan.Extras.Count);
        Assert.AreEqual(0, plan.Batches);
        Assert.IsTrue(plan.Applied);
        Assert.IsFalse(diff.HasDifferences);
        Assert.AreEqual(0, service.Diagnostics.RoundtripsOf("ExecuteMultiple"));
    }

    [TestMethod]
    public async Task DryRun_ReadsOneQueryPerTableAndRelationship_AndWritesNothing()
    {
        using var workspace = Workspace.Golden();
        var service = Acme.Service();

        var result = await _data.ImportAsync(service, Import(workspace.Source, apply: false), CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(9, result.Changes.Count);
        Assert.AreEqual(4, service.Diagnostics.TotalRoundtrips, "three tables and one relationship");
        Assert.AreEqual(0, service.Rows("acme_setting").Count);
        Assert.AreEqual("create acme_region 30000000-0000-0000-0000-000000000001", result.Changes[0].ToString());
        Assert.AreEqual("associate acme_setting_region 20000000-0000-0000-0000-000000000001 -> 30000000-0000-0000-0000-000000000001", result.Changes[6].ToString());
    }

    [TestMethod]
    public void Convert_FolderToZipAndBack_KeepsTheFiles_AndIsDeterministic()
    {
        using var workspace = Workspace.Golden();
        var zip = Path.Combine(workspace.Root, "out", "data.zip");
        var again = Path.Combine(workspace.Root, "again.zip");
        var back = Path.Combine(workspace.Root, "back");

        var packed = _data.Convert(workspace.Source, zip);
        _data.Convert(workspace.Source, again);
        var unpacked = _data.Convert(new DataSource(zip), back);

        Assert.IsTrue(packed.Changed);
        Assert.IsTrue(unpacked.Changed);
        Assert.AreEqual(2, unpacked.Rows["acme_setting"]);
        CollectionAssert.AreEqual(File.ReadAllBytes(zip), File.ReadAllBytes(again));
        using (var archive = ZipFile.OpenRead(zip))
        {
            CollectionAssert.AreEqual(new[] { "[Content_Types].xml", "data.xml", "data_schema.xml" }, archive.Entries.Select(entry => entry.FullName).ToArray());
            Assert.IsTrue(archive.Entries.All(entry => entry.LastWriteTime.DateTime == new DateTime(1980, 1, 1)));
        }

        Assert.AreEqual(Acme.Golden("data.xml"), File.ReadAllText(Path.Combine(back, "data.xml")));
        Assert.AreEqual(workspace.Read("data_schema.xml"), File.ReadAllText(Path.Combine(back, "data_schema.xml")));
        Assert.IsFalse(_data.Convert(workspace.Source, zip).Changed);
        Assert.IsFalse(_data.Convert(new DataSource(zip), back).Changed);
    }

    [TestMethod]
    public async Task ZipPackages_AreExportedImportedAndDiffed()
    {
        using var workspace = Workspace.Golden();
        var zip = Path.Combine(workspace.Root, "data.zip");
        _data.Convert(workspace.Source, zip);
        var target = Acme.Service();

        await _data.ImportAsync(target, Import(new DataSource(zip)), CancellationToken.None);
        var exported = await _data.ExportAsync(target, new DataSource(zip), CancellationToken.None);

        Assert.IsFalse(exported.Changed);
        Assert.IsFalse((await _data.DiffAsync(target, new DataSource(zip), CancellationToken.None)).HasDifferences);
        using var archive = ZipFile.OpenRead(zip);
        using var reader = new StreamReader(archive.GetEntry("[Content_Types].xml")!.Open());
        Assert.AreEqual(DataPackage.ContentTypes, reader.ReadToEnd());
    }

    [TestMethod]
    public async Task ExportToANewZip_TakesTheSchemaOption()
    {
        using var workspace = new Workspace();
        var zip = Path.Combine(workspace.Root, "new.zip");

        var result = await _data.ExportAsync(Acme.Seeded(), new DataSource(zip, workspace.PathOf("data_schema.xml")), CancellationToken.None);

        Assert.IsTrue(result.Changed);
        using var archive = ZipFile.OpenRead(zip);
        using var reader = new StreamReader(archive.GetEntry("data.xml")!.Open());
        Assert.AreEqual(Acme.Golden("data.xml"), reader.ReadToEnd());
    }

    [TestMethod]
    public async Task ExportToAFolder_WithTheSchemaElsewhere_WritesOnlyTheData()
    {
        using var workspace = new Workspace();
        var target = Path.Combine(workspace.Root, "export");

        await _data.ExportAsync(Acme.Seeded(), new DataSource(target, workspace.PathOf("data_schema.xml")), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "data.xml" }, Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
        var bytes = File.ReadAllBytes(Path.Combine(target, "data.xml"));
        CollectionAssert.AreEqual("<?xml"u8.ToArray(), bytes.Take(5).ToArray(), "no byte order mark");
    }

    [TestMethod]
    public void Convert_NeedsADataFile()
    {
        using var workspace = new Workspace();

        var error = Assert.ThrowsExactly<D365Tools.Runtime.Errors.D365Exception>(() => _data.Convert(workspace.Source, Path.Combine(workspace.Root, "out.zip")));

        Assert.AreEqual("configdata.data.fileMissing", error.ErrorCode);
        Assert.IsFalse(File.Exists(Path.Combine(workspace.Root, "out.zip")));
    }

    [TestMethod]
    public void TemplateSample_IsValid()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "template", "configdata");

        var result = _data.Convert(new DataSource(folder), Path.Combine(Path.GetTempPath(), "d4-template-" + Guid.NewGuid().ToString("N") + ".zip"));

        Assert.AreEqual(2, result.Rows["acme_setting"]);
        Assert.AreEqual(File.ReadAllText(Path.Combine(folder, "data.xml")), DataXml.Write(
            Schema.SchemaLoader.Parse(File.ReadAllText(Path.Combine(folder, "data_schema.xml")), "s"),
            DataXml.Read(File.ReadAllText(Path.Combine(folder, "data.xml")), "d", Schema.SchemaLoader.Parse(File.ReadAllText(Path.Combine(folder, "data_schema.xml")), "s"))),
            "the sample is in normal form");
        Assert.IsNotNull(DeletionList.Parse(File.ReadAllText(Path.Combine(folder, "deletions.json")), "x", Schema.SchemaLoader.Parse(File.ReadAllText(Path.Combine(folder, "data_schema.xml")), "s")));
    }
}
