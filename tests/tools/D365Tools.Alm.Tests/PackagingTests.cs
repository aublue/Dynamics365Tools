// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Packaging;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Connection.Platform;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class PackagingTests
{
    private readonly IProcessRunner _runner = Substitute.For<IProcessRunner>();

    private void ExitsWith(int code) =>
        _runner.RunAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(new ProcessResult(code, string.Empty));

    private string[] Arguments() => [.. (IReadOnlyList<string>)_runner.ReceivedCalls().Single().GetArguments()[1]!];

    [TestMethod]
    public async Task Unpack_RunsTheLocalToolWithBothPackageTypes()
    {
        ExitsWith(0);

        await new PacSolutionPackager(_runner).UnpackAsync("/w/s.zip", "/w/src", CancellationToken.None);

        await _runner.Received(1).RunAsync("dotnet", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
        CollectionAssert.AreEqual(new[] { "tool", "run", "pac", "solution", "unpack", "--zipfile", "/w/s.zip", "--folder", "/w/src", "--packagetype", "Both" }, Arguments());
    }

    [TestMethod]
    public async Task Pack_WithMap_PassesTheMappingFile()
    {
        ExitsWith(0);

        await new PacSolutionPackager(_runner).PackUnmanagedAsync("/w/src", "/w/s.zip", "/w/map.xml", CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "tool", "run", "pac", "solution", "pack", "--zipfile", "/w/s.zip", "--folder", "/w/src", "--packagetype", "Unmanaged", "--map", "/w/map.xml" }, Arguments());
    }

    [TestMethod]
    public async Task Pack_WithoutMap_HasNoMapOption()
    {
        ExitsWith(0);

        await new PacSolutionPackager(_runner).PackUnmanagedAsync("/w/src", "/w/s.zip", null, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "tool", "run", "pac", "solution", "pack", "--zipfile", "/w/s.zip", "--folder", "/w/src", "--packagetype", "Unmanaged" }, Arguments());
    }

    [TestMethod]
    public async Task NotStarted_IsTheNotInstalledError()
    {
        ExitsWith(ProcessResult.NotStarted);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new PacSolutionPackager(_runner).UnpackAsync("a", "b", CancellationToken.None));

        Assert.AreEqual("alm.packager.notInstalled", error.ErrorCode);
        Assert.AreEqual("pac solution unpack", error.Argument("command"));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(-2)]
    public async Task NonZeroExit_IsTheFailedError(int code)
    {
        ExitsWith(code);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new PacSolutionPackager(_runner).PackUnmanagedAsync("a", "b", null, CancellationToken.None));

        Assert.AreEqual("alm.packager.failed", error.ErrorCode);
        Assert.AreEqual("pac solution pack", error.Argument("command"));
        Assert.AreEqual(code.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Argument("exitCode"));
    }
}

[TestClass]
public sealed class SolutionSourceTests
{
    private const string Manifest = "<ImportExportXml><SolutionManifest><UniqueName>{0}</UniqueName></SolutionManifest></ImportExportXml>";

    [TestMethod]
    public void ReadUniqueName_IsTrimmed()
    {
        using var dir = new TempDir();
        dir.Write("Other/Solution.xml", Manifest.Replace("{0}", "\n  acme_dev_feature \n", System.StringComparison.Ordinal));

        Assert.AreEqual("acme_dev_feature", SolutionSource.ReadUniqueName(dir.Path));
    }

    [TestMethod]
    public void ReadUniqueName_OfTheFixture() =>
        Assert.AreEqual("MinimalSpike", SolutionSource.ReadUniqueName(System.IO.Path.Combine(System.AppContext.BaseDirectory, "Fixtures", "minimal-solution", "src")));

    [TestMethod]
    public void MissingManifest_IsTheSolutionManifestError()
    {
        using var dir = new TempDir();

        var error = Assert.ThrowsExactly<D365Exception>(() => SolutionSource.ReadUniqueName(dir.Path));

        Assert.AreEqual(SolutionErrorKeys.ManifestNotFound.Value, error.ErrorCode);
        Assert.AreEqual(dir.Combine("Other", "Solution.xml"), error.Argument("path"));
    }

    [TestMethod]
    [DataRow("<ImportExportXml><SolutionManifest><UniqueName> </UniqueName></SolutionManifest></ImportExportXml>")]
    [DataRow("<ImportExportXml><SolutionManifest /></ImportExportXml>")]
    [DataRow("<ImportExportXml />")]
    public void MissingUniqueName_IsAKeyedError(string xml)
    {
        using var dir = new TempDir();
        dir.Write("Other/Solution.xml", xml);

        var error = Assert.ThrowsExactly<D365Exception>(() => SolutionSource.ReadUniqueName(dir.Path));

        Assert.AreEqual("alm.solution.uniqueNameMissing", error.ErrorCode);
        Assert.AreEqual(dir.Combine("Other", "Solution.xml"), error.Argument("path"));
    }
}
