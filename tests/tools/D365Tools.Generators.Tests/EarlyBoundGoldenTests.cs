// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Generators.Hosting;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests;

/// <summary>
/// End-to-end runs of the early-bound generator against the hand-made snapshot under tests/fixtures/metadata,
/// compared with Expected/earlybound. The contract test project compiles that expected output.
/// </summary>
[TestClass]
public sealed class EarlyBoundGoldenTests
{
    private static TempDirectory Fixture()
    {
        var temp = TempDirectory.FromFixture("earlybound");
        var snapshot = Path.Combine(TestPaths.Root, "tests", "fixtures", "metadata");
        foreach (var file in Directory.EnumerateFiles(snapshot, "*", SearchOption.AllDirectories))
        {
            temp.Write(Path.Combine("metadata", Path.GetRelativePath(snapshot, file)), File.ReadAllText(file));
        }

        return temp;
    }

    private static (int ExitCode, string Output) Run(string root, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        var exitCode = GeneratorHost.CreateDefault(output).Run(["--root", root, .. args], Environment.CurrentDirectory);
        return (exitCode, output.ToString());
    }

    [TestMethod]
    public void Fixture_FirstRun_WritesExpectedFiles()
    {
        using var temp = Fixture();

        var (exitCode, output) = Run(temp.Path);

        Assert.AreEqual(GeneratorHost.Success, exitCode, output);
        Golden.AssertDirectory("earlybound/generated", temp.File("generated"));
        Golden.AssertText("earlybound.output.txt", output);
    }

    [TestMethod]
    public void Fixture_SecondRun_ChangesNothing()
    {
        using var temp = Fixture();
        Run(temp.Path);

        var (exitCode, output) = Run(temp.Path);
        var (checkExitCode, checkOutput) = Run(temp.Path, "--check");

        Assert.AreEqual(GeneratorHost.Success, exitCode);
        StringAssert.EndsWith(output, " generated file(s) up to date.\n", StringComparison.Ordinal);
        Assert.AreEqual(GeneratorHost.Success, checkExitCode);
        Assert.AreEqual(output, checkOutput);
    }

    [TestMethod]
    public void Fixture_TableRemovedFromConfiguration_DeletesItsGeneratedFiles()
    {
        using var temp = Fixture();
        Run(temp.Path);
        temp.Write("d365tools.config.json", temp.Read("d365tools.config.json").Replace("\"contact\", ", string.Empty, StringComparison.Ordinal));

        var (exitCode, output) = Run(temp.Path);

        Assert.AreEqual(GeneratorHost.Success, exitCode, output);
        StringAssert.Contains(output, "  delete generated/earlybound/Tables/Contact.g.cs\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "  update generated/earlybound/EarlyBound.projitems\n", StringComparison.Ordinal);
        Assert.IsFalse(File.Exists(temp.File("generated/earlybound/Tables/Contact.g.cs")));
        Assert.IsFalse(temp.Read("generated/earlybound/EarlyBound.projitems").Contains("Contact", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("earlybound-invalid")]
    [DataRow("earlybound-unreadable")]
    public void InvalidSnapshot_ReportsExpectedDiagnosticsAndWritesNothing(string fixture)
    {
        using var temp = TempDirectory.FromFixture(fixture);

        var (exitCode, output) = Run(temp.Path, "--check");

        Assert.AreEqual(GeneratorHost.Failure, exitCode);
        Golden.AssertText(fixture + ".output.txt", output);
        Assert.IsFalse(Directory.Exists(temp.File("generated")));
    }
}
