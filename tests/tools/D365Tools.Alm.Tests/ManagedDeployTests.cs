// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class ManagedDeployTests
{
    private static readonly Guid _jobId = Guid.Parse("cccccccc-0000-0000-0000-000000000004");

    private static string Manifest(string managed, string uniqueName = "<UniqueName>Main</UniqueName>") =>
        "<ImportExportXml><SolutionManifest>" + uniqueName + "<Managed>" + managed + "</Managed></SolutionManifest></ImportExportXml>";

    private static string Zip(TempDir dir, string? solutionXml, string name = "Main_managed.zip")
    {
        var path = dir.Combine(name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        if (solutionXml is not null)
        {
            using var writer = new StreamWriter(archive.CreateEntry("solution.xml").Open());
            writer.Write(solutionXml);
        }

        archive.CreateEntry("customizations.xml");
        return path;
    }

    private static void JobSucceeds(AlmHarness harness)
    {
        var job = new Entity("asyncoperation", _jobId) { ["statuscode"] = new OptionSetValue(30) };
        harness.Service.RetrieveAsync("asyncoperation", _jobId, Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>()).Returns(job);
    }

    private static ParameterCollection Started() => new() { { "AsyncOperationId", _jobId }, { "ImportJobKey", "key" } };

    [TestMethod]
    public void RequireManagedZip_ReturnsTheNameOfAManagedZip_AndRefusesAnUnmanagedOneWithoutTouchingTheService()
    {
        using var harness = new AlmHarness();

        Assert.AreEqual("Main", harness.Alm.RequireManagedZip(Zip(harness.Dir, Manifest("1"))));
        var error = Assert.ThrowsExactly<D365Exception>(() => harness.Alm.RequireManagedZip(Zip(harness.Dir, Manifest("0"), "Other.zip")));

        Assert.AreEqual(AlmErrorKeys.NotManaged, error.Error.Key);
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task StageAndUpgrade_ImportsTheZipAsIs_WaitsForTheJob_AndTakesNoLock()
    {
        using var harness = new AlmHarness();
        var zip = Zip(harness.Dir, Manifest("1"));
        harness.Service.ExecuteAsync(Arg.Any<StageAndUpgradeAsyncRequest>(), Arg.Any<CancellationToken>()).Returns(new StageAndUpgradeAsyncResponse { Results = Started() });
        JobSucceeds(harness);

        var result = await harness.Alm.DeployManagedAsync(harness.Service, new ManagedDeployRequest(zip, StageAndUpgrade: true), CancellationToken.None);

        Assert.AreEqual(new DeployResult("Main", _jobId, 0), result);
        var request = harness.Service.Executed<StageAndUpgradeAsyncRequest>().Single();
        CollectionAssert.AreEqual(File.ReadAllBytes(zip), request.CustomizationFile);
        Assert.IsFalse(request.OverwriteUnmanagedCustomizations);
        Assert.IsTrue(request.PublishWorkflows);
        Assert.AreEqual(0, harness.Service.Executed<ImportSolutionAsyncRequest>().Count);
        harness.Locks.DidNotReceiveWithAnyArgs().Create(default!, default!);
        await harness.Service.Received(1).RetrieveAsync("asyncoperation", _jobId, Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task WithoutStageAndUpgrade_RunsAPlainAsyncImport()
    {
        using var harness = new AlmHarness();
        var zip = Zip(harness.Dir, Manifest("1"));
        harness.Service.ExecuteAsync(Arg.Any<ImportSolutionAsyncRequest>(), Arg.Any<CancellationToken>()).Returns(new ImportSolutionAsyncResponse { Results = Started() });
        JobSucceeds(harness);

        var result = await harness.Alm.DeployManagedAsync(harness.Service, new ManagedDeployRequest(zip, StageAndUpgrade: false), CancellationToken.None);

        Assert.AreEqual(_jobId, result.AsyncOperationId);
        var request = harness.Service.Executed<ImportSolutionAsyncRequest>().Single();
        CollectionAssert.AreEqual(File.ReadAllBytes(zip), request.CustomizationFile);
        Assert.IsFalse(request.OverwriteUnmanagedCustomizations);
        Assert.IsTrue(request.PublishWorkflows);
        Assert.AreEqual(0, harness.Service.Executed<StageAndUpgradeAsyncRequest>().Count);
    }

    [TestMethod]
    [DataRow("unmanaged")]
    [DataRow("no manifest")]
    [DataRow("no unique name")]
    [DataRow("no solution manifest")]
    [DataRow("no managed flag")]
    [DataRow("invalid xml")]
    [DataRow("not a zip")]
    [DataRow("missing")]
    public async Task AnythingButAManagedZip_IsRefusedBeforeImporting(string kind)
    {
        using var harness = new AlmHarness();
        var zip = kind switch
        {
            "unmanaged" => Zip(harness.Dir, Manifest("0")),
            "no manifest" => Zip(harness.Dir, null),
            "no unique name" => Zip(harness.Dir, Manifest("1", string.Empty)),
            "no solution manifest" => Zip(harness.Dir, "<ImportExportXml/>"),
            "no managed flag" => Zip(harness.Dir, "<ImportExportXml><SolutionManifest><UniqueName>Main</UniqueName></SolutionManifest></ImportExportXml>"),
            "invalid xml" => Zip(harness.Dir, "<ImportExportXml>"),
            "not a zip" => harness.Dir.Write("Main_managed.zip", "plain text"),
            _ => harness.Dir.Combine("missing.zip"),
        };

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.DeployManagedAsync(harness.Service, new ManagedDeployRequest(zip, true), CancellationToken.None));

        Assert.AreEqual(AlmErrorKeys.NotManaged, error.Error.Key);
        Assert.AreEqual(zip, error.Argument("path"));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }
}
