// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Export;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class ExportTests
{
    private const string Summary = "{\"version\":1,\"forms\":[{\"webResourceName\":\"acme_/a.js\"}]}";
    private const string ManifestCrlf = "﻿<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ImportExportXml><SolutionManifest><UniqueName>acme_dev</UniqueName></SolutionManifest></ImportExportXml>";

    private static void ExportReturns(AlmHarness harness) =>
        harness.Service.ExecuteAsync(Arg.Any<ExportSolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<ExportSolutionRequest>();
                return new ExportSolutionResponse { Results = new ParameterCollection { { "ExportSolutionFile", System.Text.Encoding.UTF8.GetBytes(request.SolutionName + (request.Managed ? "-managed" : "-unmanaged")) } } };
            });

    private static void UnpackWrites(AlmHarness harness, string builtContent) =>
        harness.Packager.UnpackAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var zip = call.ArgAt<string>(0);
                var folder = call.ArgAt<string>(1);
                Assert.AreEqual("acme_dev-unmanaged", File.ReadAllText(zip));
                Assert.AreEqual("acme_dev-managed", File.ReadAllText(Path.Combine(Path.GetDirectoryName(zip)!, "acme_dev_managed.zip")));
                Assert.AreEqual("acme_dev.zip", Path.GetFileName(zip));
                Directory.CreateDirectory(Path.Combine(folder, "Other"));
                Directory.CreateDirectory(Path.Combine(folder, "WebResources", "acme_"));
                File.WriteAllText(Path.Combine(folder, "Other", "Solution.xml"), ManifestCrlf);
                File.WriteAllText(Path.Combine(folder, "WebResources", "acme_", "a.js"), builtContent);
                File.WriteAllText(Path.Combine(folder, "WebResources", "acme_", "a.js.data.xml"), "﻿<WebResource />");
                return Task.CompletedTask;
            });

    private static ExportRequest Request(AlmHarness harness) =>
        new("acme_dev", harness.Dir.Combine("repo"), new BuildArtifacts([], harness.Dir.Combine("dist")), [harness.Dir.Combine("src")]);

    private static void Build(AlmHarness harness)
    {
        harness.Dir.Write("src/a.ts", "source");
        File.SetLastWriteTimeUtc(harness.Dir.Combine("src/a.ts"), DateTime.UtcNow.AddHours(-1));
        harness.Dir.Write("dist/registration-summary.json", Summary);
        harness.Dir.Write("dist/acme_/a.js", "built");
    }

    [TestMethod]
    public async Task Export_UnpacksBothPartsNormalizesDetachesAndUpdatesTheRepository()
    {
        using var harness = new AlmHarness();
        Build(harness);
        harness.Dir.Write("repo/WebResources/acme_/old.js.data.xml", "gone");
        harness.Dir.Write("repo/.gitkeep", string.Empty);
        ExportReturns(harness);
        UnpackWrites(harness, "built");

        var result = await harness.Alm.ExportAsync(harness.Service, Request(harness), CancellationToken.None);

        Assert.AreEqual("acme_dev", result.SolutionName);
        CollectionAssert.AreEqual(new[] { "Other/Solution.xml", "WebResources/acme_/a.js.data.xml" }, result.Diff.Added.ToArray());
        CollectionAssert.AreEqual(new[] { "WebResources/acme_/old.js.data.xml" }, result.Diff.Removed.ToArray());
        Assert.AreEqual(0, result.Diff.Changed.Count);
        Assert.AreEqual(1, result.NormalizedFiles);
        CollectionAssert.AreEqual(new[] { "WebResources/acme_/a.js" }, result.DetachedBinaries.ToArray());
        Assert.IsTrue(File.ReadAllText(harness.Dir.Combine("repo/Other/Solution.xml")).Contains("?>\n<ImportExportXml>", StringComparison.Ordinal));
        Assert.IsFalse(File.Exists(harness.Dir.Combine("repo/WebResources/acme_/a.js")));
        Assert.IsFalse(File.Exists(harness.Dir.Combine("repo/WebResources/acme_/old.js.data.xml")));
        Assert.IsTrue(File.Exists(harness.Dir.Combine("repo/.gitkeep")));
        var exports = harness.Service.Executed<ExportSolutionRequest>();
        CollectionAssert.AreEqual(new[] { false, true }, exports.Select(request => request.Managed).ToArray());
        Assert.IsTrue(exports.All(request => request.SolutionName == "acme_dev"));
    }

    [TestMethod]
    public async Task Export_StaleBuild_FailsBeforeTouchingDataverse()
    {
        using var harness = new AlmHarness();
        Build(harness);
        File.SetLastWriteTimeUtc(harness.Dir.Combine("src/a.ts"), DateTime.UtcNow.AddHours(1));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.ExportAsync(harness.Service, Request(harness), CancellationToken.None));

        Assert.AreEqual("alm.build.stale", error.ErrorCode);
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Export_ExportedBinaryDiffersFromTheBuild_LeavesTheRepositoryUnchanged()
    {
        using var harness = new AlmHarness();
        Build(harness);
        harness.Dir.Write("repo/keep.xml", "kept");
        ExportReturns(harness);
        UnpackWrites(harness, "stale-in-dev");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.ExportAsync(harness.Service, Request(harness), CancellationToken.None));

        Assert.AreEqual("alm.export.binaryMismatch", error.ErrorCode);
        CollectionAssert.AreEqual(new[] { harness.Dir.Combine("repo", "keep.xml") }, Directory.GetFiles(harness.Dir.Combine("repo"), "*", SearchOption.AllDirectories));
    }
}

[TestClass]
public sealed class DeployTests
{
    private static readonly Guid _jobId = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    private static DeployRequest Request(AlmHarness harness, BuildArtifacts? artifacts = null)
    {
        harness.Dir.Write("sol/Other/Solution.xml", "<ImportExportXml><SolutionManifest><UniqueName>acme_dev</UniqueName></SolutionManifest></ImportExportXml>");
        harness.Dir.Write("sol/WebResources/acme_/a.js.data.xml", "<x/>");
        harness.Dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"acme_/a.js\"}]}");
        harness.Dir.Write("dist/acme_/a.js", "built");
        return new DeployRequest(harness.Dir.Combine("sol"), artifacts ?? new BuildArtifacts([], harness.Dir.Combine("dist")), AlmHarness.Lock());
    }

    private static void PackWritesZip(AlmHarness harness) =>
        harness.Packager.PackUnmanagedAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                File.WriteAllText(call.ArgAt<string>(1), "ZIP");
                return Task.CompletedTask;
            });

    private static void ImportStarts(AlmHarness harness, Action? during = null) =>
        harness.Service.ExecuteAsync(Arg.Any<ImportSolutionAsyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                during?.Invoke();
                return new ImportSolutionAsyncResponse { Results = new ParameterCollection { { "AsyncOperationId", _jobId }, { "ImportJobKey", "key" } } };
            });

    private static void JobReports(AlmHarness harness, params Entity[] states) =>
        harness.Service.RetrieveAsync("asyncoperation", _jobId, Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>())
            .Returns(states[0], states.Skip(1).ToArray());

    private static Entity Job(int? status, string? message = null, string? friendly = null)
    {
        var job = new Entity("asyncoperation", _jobId);
        if (status is { } value)
        {
            job["statuscode"] = new OptionSetValue(value);
        }

        job["message"] = message;
        job["friendlymessage"] = friendly;
        return job;
    }

    [TestMethod]
    public async Task Deploy_PacksWithMapping_ImportsUnderTheLock_PollsAndReleases()
    {
        using var harness = new AlmHarness();
        var request = Request(harness);
        string? map = null;
        harness.Packager.PackUnmanagedAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                File.WriteAllText(call.ArgAt<string>(1), "ZIP");
                map = Encoding.UTF8.GetString(File.ReadAllBytes(call.ArgAt<string>(2)));
                return Task.CompletedTask;
            });
        string? holderDuringImport = null;
        ImportStarts(harness, () => holderDuringImport = harness.Holder()?.Owner);
        JobReports(harness, Job(20), Job(null), Job(30));

        var result = await harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None);

        Assert.AreEqual(new DeployResult("acme_dev", _jobId, 1), result);
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Mapping>\n  <FileToFile map=\"WebResources/acme_/a.js\" to=\"../dist/acme_/a.js\" />\n</Mapping>\n", map);
        await harness.Packager.Received(1).PackUnmanagedAsync(harness.Dir.Combine("sol"), Arg.Is<string>(zip => zip.EndsWith("solution.zip", StringComparison.Ordinal)), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        var import = harness.Service.Executed<ImportSolutionAsyncRequest>().Single();
        CollectionAssert.AreEqual("ZIP"u8.ToArray(), import.CustomizationFile);
        Assert.IsFalse(import.OverwriteUnmanagedCustomizations);
        Assert.IsTrue(import.PublishWorkflows);
        Assert.AreEqual("agent-a", holderDuringImport);
        Assert.IsNull(harness.Holder());
        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5) }, harness.Clock.Delays);
        harness.Locks.Received().Create(harness.Service, "dvt_DeploymentLock");
        await harness.Service.Received().RetrieveAsync(
            "asyncoperation",
            _jobId,
            Arg.Is<ColumnSet>(columns => columns.Columns.SequenceEqual(new[] { "statuscode", "message", "friendlymessage" })),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Deploy_WithoutMappedFiles_PacksWithoutMap()
    {
        using var harness = new AlmHarness();
        var request = Request(harness, BuildArtifacts.None);
        PackWritesZip(harness);
        ImportStarts(harness);
        JobReports(harness, Job(30));

        var result = await harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None);

        Assert.AreEqual(0, result.MappedFiles);
        await harness.Packager.Received(1).PackUnmanagedAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Is<string?>(map => map == null), Arg.Any<CancellationToken>());
        Assert.AreEqual(0, harness.Clock.Delays.Count);
    }

    [TestMethod]
    public async Task Deploy_MissingBuildOutput_FailsBeforePackingOrLocking()
    {
        using var harness = new AlmHarness();
        var request = Request(harness);
        File.Delete(harness.Dir.Combine("dist/acme_/a.js"));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("alm.build.outputMissing", error.ErrorCode);
        Assert.AreEqual(Path.Combine(harness.Dir.Combine("dist"), "acme_/a.js"), error.Argument("path"));
        Assert.AreEqual(0, harness.Packager.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Deploy_LockHeldByAnother_DoesNotImport()
    {
        using var harness = new AlmHarness();
        var request = Request(harness);
        PackWritesZip(harness);
        await harness.Store.TryCreateAsync(new Locking.LockState("agent-b", harness.Clock.Now, harness.Clock.Now.AddMinutes(5)), CancellationToken.None);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("alm.lock.held", error.ErrorCode);
        Assert.AreEqual(0, harness.Service.Executed<ImportSolutionAsyncRequest>().Count);
        Assert.AreEqual("agent-b", harness.Holder()!.Owner);
    }

    [TestMethod]
    [DataRow(31, "failed", "plain", "friendly", "friendly")]
    [DataRow(31, "failed", "plain", null, "plain")]
    [DataRow(32, "canceled", null, null, "")]
    public async Task Deploy_FailedImport_IsAKeyedError_AndReleasesTheLock(int status, string statusText, string? message, string? friendly, string expected)
    {
        using var harness = new AlmHarness();
        var request = Request(harness);
        PackWritesZip(harness);
        ImportStarts(harness);
        JobReports(harness, Job(status, message, friendly));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("alm.deploy.importFailed", error.ErrorCode);
        Assert.AreEqual(statusText, error.Argument("status"));
        Assert.AreEqual(expected, error.Argument("message"));
        Assert.IsNull(harness.Holder());
    }

    [TestMethod]
    public async Task Deploy_ImportNotFinishedInTime_TimesOut()
    {
        using var harness = new AlmHarness(new ImportPolling(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3)));
        var request = Request(harness);
        PackWritesZip(harness);
        ImportStarts(harness);
        JobReports(harness, Job(20));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => harness.Alm.DeployAsync(harness.Service, request, CancellationToken.None));

        Assert.AreEqual("alm.deploy.importTimeout", error.ErrorCode);
        Assert.AreEqual("3", error.Argument("minutes"));
        Assert.AreEqual(3, harness.Clock.Delays.Count);
        await harness.Service.Received(3).RetrieveAsync("asyncoperation", _jobId, Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>());
        Assert.IsNull(harness.Holder());
    }

    [TestMethod]
    public void ImportPolling_Default_Is5SecondsAnd30Minutes() =>
        Assert.AreEqual(new ImportPolling(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(30)), ImportPolling.Default);
}
