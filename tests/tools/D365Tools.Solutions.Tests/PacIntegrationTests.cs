// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

/// <summary>
/// Opt-in tests against the real <c>pac</c> (local tool of <c>spikes/s5-pac-linux</c>, installed with
/// <c>dotnet tool restore</c>). They run only when <c>D365TOOLS_PAC_TESTS=1</c> and pac starts; otherwise they are inconclusive.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class PacIntegrationTests
{
    private static string ToolDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Dynamics365Tools.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory!.FullName, "spikes", "s5-pac-linux");
    }

    private static bool Pac(string arguments, out string output)
    {
        var start = new ProcessStartInfo("dotnet", "pac " + arguments)
        {
            WorkingDirectory = ToolDirectory(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        using var process = Process.Start(start)!;
        output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private static void RequirePac()
    {
        var enabled = Environment.GetEnvironmentVariable("D365TOOLS_PAC_TESTS") == "1";
        if (!enabled || (!Pac("solution pack", out var output) && !output.Contains("--zipfile", StringComparison.Ordinal)))
        {
            Assert.Inconclusive("pac is not enabled (D365TOOLS_PAC_TESTS=1) or not installed (dotnet tool restore in spikes/s5-pac-linux).");
        }
    }

    private static void PacOk(string arguments)
    {
        Assert.IsTrue(Pac(arguments, out var output), output);
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static string Tree(string folder) =>
        string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(file => Path.GetRelativePath(folder, file) + ":" + Hash(file)));

    [TestMethod]
    [TestCategory("Integration")]
    public void Pack_AfterNormalization_IsByteReproducible()
    {
        RequirePac();
        using var temp = new TempDirectory();
        var zip = Fixtures.Path("minimal-solution/MinimalSpike.zip");
        PacOk($"solution unpack -z {zip} -f {temp.Combine("src")} -p Both");
        SolutionNormalizer.Normalize(temp.Combine("src"), checkOnly: false);

        PacOk($"solution pack -z {temp.Combine("a.zip")} -f {temp.Combine("src")} -p Unmanaged");
        System.Threading.Thread.Sleep(2100);
        PacOk($"solution pack -z {temp.Combine("b.zip")} -f {temp.Combine("src")} -p Unmanaged");

        Assert.AreNotEqual(Hash(temp.Combine("a.zip")), Hash(temp.Combine("b.zip")), "pac stamps the current time");
        ZipNormalizer.NormalizeFile(temp.Combine("a.zip"), checkOnly: false);
        ZipNormalizer.NormalizeFile(temp.Combine("b.zip"), checkOnly: false);
        Assert.AreEqual(Hash(temp.Combine("a.zip")), Hash(temp.Combine("b.zip")));
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void NormalizedSource_SurvivesPackAndUnpack_Unchanged()
    {
        RequirePac();
        using var temp = new TempDirectory();
        var zip = Fixtures.Path("minimal-solution/MinimalSpike.zip");
        PacOk($"solution unpack -z {zip} -f {temp.Combine("src")} -p Both");
        SolutionNormalizer.Normalize(temp.Combine("src"), checkOnly: false);

        PacOk($"solution pack -z {temp.Combine("a.zip")} -f {temp.Combine("src")} -p Both");
        PacOk($"solution unpack -z {temp.Combine("a.zip")} -f {temp.Combine("again")} -p Both");
        SolutionNormalizer.Normalize(temp.Combine("again"), checkOnly: false);

        Assert.AreEqual(Tree(temp.Combine("src")), Tree(temp.Combine("again")));
        Assert.AreEqual(0, SolutionNormalizer.Normalize(temp.Combine("src"), checkOnly: true).Changed.Count);
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void GeneratedMapping_PacksTheBuiltWebResource()
    {
        RequirePac();
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("minimal-solution/src", "repo/solution");
        temp.WriteText("repo/dist/hello.built.js", "// built output\n");
        temp.WriteText("repo/dist/" + PackMapping.SummaryFileName, "{\"webResources\":[{\"name\":\"spk_hello.js\",\"file\":\"hello.built.js\"}]}");
        var mapping = temp.Combine("repo/mapping.xml");
        PackMapping.Write(mapping, new MappingRequest(folder, [], temp.Combine("repo/dist")));

        PacOk($"solution pack -z {temp.Combine("a.zip")} -f {folder} -p Unmanaged -m {mapping}");

        using var archive = ZipFile.OpenRead(temp.Combine("a.zip"));
        using var reader = new StreamReader(archive.GetEntry("WebResources/spk_hello.js")!.Open());
        Assert.AreEqual("// built output\n", reader.ReadToEnd());
    }
}
