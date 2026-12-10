// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.Registration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Cli.Tests;

/// <summary>
/// <c>dvt plugin manifest</c> against the dvt assembly itself, which declares no registrations. The manifest content
/// is covered by the registration tests with the sample plug-in.
/// </summary>
[TestClass]
public sealed class PluginCommandTests
{
    private static readonly string _assembly = typeof(PluginCommand).Assembly.Location;

    private static string Expected() => ManifestJson.Serialize(PluginManifestReader.Read(_assembly));

    [TestMethod]
    public async Task Manifest_WithoutOut_WritesTheManifestToStandardOutput()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(Expected(), harness.Out.ToString());
        StringAssert.Contains(harness.Out.ToString(), "\"name\": \"dvt\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Manifest_WithOut_CreatesTheDirectoryAndWritesTheFile()
    {
        using var harness = new CliHarness();
        var target = Path.Combine(harness.Directory, "nested", "registration.json");

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--out", target);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(Expected(), File.ReadAllText(target));
        Assert.AreEqual(string.Empty, harness.Out.ToString(), "State-changing commands print nothing without --json.");
    }

    [TestMethod]
    public async Task Manifest_WithOutAndJson_WritesTheSummary()
    {
        using var harness = new CliHarness();
        var target = Path.Combine(harness.Directory, "registration.json");

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--out", target, "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "{\"path\":" + System.Text.Json.JsonSerializer.Serialize(target) + ",\"pluginTypes\":0,\"steps\":0,\"customApis\":0}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Check_UpToDate_ExitsWithSuccess()
    {
        using var harness = new CliHarness();
        var target = Path.Combine(harness.Directory, "registration.json");
        await File.WriteAllTextAsync(target, Expected().Replace("\n", "\r\n", StringComparison.Ordinal));

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--out", target, "--check");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual($"{target} is up to date: 0 plug-in type(s), 0 step(s), 0 custom API(s).", harness.Out.ToString().TrimEnd());
        Assert.AreEqual(Expected().Replace("\n", "\r\n", StringComparison.Ordinal), await File.ReadAllTextAsync(target));
    }

    [TestMethod]
    public async Task Check_Different_ExitsWithFailure_AndLeavesTheFile()
    {
        using var harness = new CliHarness();
        var target = Path.Combine(harness.Directory, "registration.json");
        await File.WriteAllTextAsync(target, "{}\n");

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--out", target, "--check", "--json");

        Assert.AreEqual(1, exitCode);
        StringAssert.EndsWith(harness.Out.ToString().TrimEnd(), ",\"upToDate\":false}", StringComparison.Ordinal);
        Assert.AreEqual("{}\n", await File.ReadAllTextAsync(target));
    }

    [TestMethod]
    public async Task Check_MissingFile_ExitsWithFailure()
    {
        using var harness = new CliHarness();
        var target = Path.Combine(harness.Directory, "registration.json");

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--out", target, "--check");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(
            $"{target} differs from the registration attributes; run dvt plugin manifest with --out {target} and commit the result.",
            harness.Out.ToString().TrimEnd());
        Assert.IsFalse(File.Exists(target));
    }

    [TestMethod]
    public async Task Check_WithoutOut_IsUsageError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("plugin", "manifest", _assembly, "--check");

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual("error cli.usage.checkNeedsOut: --check compares with a manifest file; pass it with --out.", harness.Error.ToString().TrimEnd());
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task MissingAssembly_ReportsTheRegistrationKey()
    {
        using var harness = new CliHarness();
        var missing = Path.Combine(harness.Directory, "missing.dll");

        var exitCode = await harness.RunAsync("plugin", "manifest", missing);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(
            $"error registration.assembly.notFound: The assembly {missing} does not exist. Build the plug-in project first.",
            harness.Error.ToString().TrimEnd());
    }
}
