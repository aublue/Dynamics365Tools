// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Alm.Export;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class BuildFreshnessTests
{
    private static readonly DateTime _built = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

    private static string Summary(params string[] names) =>
        "{\"version\":1,\"forms\":[" + string.Join(",", names.Select(name => "{\"webResourceName\":\"" + name + "\"}")) + "]}";

    private static string Touch(string file, DateTime time)
    {
        File.SetLastWriteTimeUtc(file, time);
        return file;
    }

    [TestMethod]
    public void OutputFiles_AreAssembliesThenSummaryThenWebResources()
    {
        using var dir = new TempDir();
        dir.Write("dist/registration-summary.json", Summary("acme_/b.js", "acme_/a.js"));
        var artifacts = new BuildArtifacts([new PluginAssemblyInput("P", "/bin/P.dll")], dir.Combine("dist"));

        CollectionAssert.AreEqual(
            new[] { "/bin/P.dll", dir.Combine("dist", "registration-summary.json"), dir.Combine("dist", "acme_/b.js"), dir.Combine("dist", "acme_/a.js") },
            artifacts.OutputFiles().ToArray());
        CollectionAssert.AreEqual(new[] { "acme_/b.js", "acme_/a.js" }, artifacts.WebResourceNames().ToArray());
    }

    [TestMethod]
    public void OutputFiles_WithoutSummary_ListOnlyTheSummary()
    {
        var artifacts = new BuildArtifacts([], "/nowhere");

        CollectionAssert.AreEqual(new[] { Path.Combine("/nowhere", "registration-summary.json") }, artifacts.OutputFiles().ToArray());
    }

    [TestMethod]
    public void None_HasNoOutputs()
    {
        Assert.AreEqual(0, BuildArtifacts.None.OutputFiles().Count);
        Assert.AreEqual(0, BuildArtifacts.None.WebResourceNames().Count);
    }

    [TestMethod]
    public void MissingOutput_IsAKeyedError()
    {
        using var dir = new TempDir();
        var artifacts = new BuildArtifacts([new PluginAssemblyInput("P", dir.Combine("P.dll"))], null);

        var error = Assert.ThrowsExactly<D365Exception>(() => BuildFreshness.Check(artifacts, [dir.Path]));

        Assert.AreEqual("alm.build.outputMissing", error.ErrorCode);
        Assert.AreEqual(dir.Combine("P.dll"), error.Argument("path"));
    }

    [TestMethod]
    public void SourceNewerThanTheOldestOutput_IsStale()
    {
        using var dir = new TempDir();
        var older = Touch(dir.Write("out/P.dll", "x"), _built);
        Touch(dir.Write("out/Q.dll", "x"), _built.AddMinutes(5));
        Touch(dir.Write("src/A.cs", "x"), _built.AddMinutes(1));
        var newest = Touch(dir.Write("src/deep/B.cs", "x"), _built.AddMinutes(2));
        var artifacts = new BuildArtifacts([new PluginAssemblyInput("P", older), new PluginAssemblyInput("Q", dir.Combine("out/Q.dll"))], null);

        var error = Assert.ThrowsExactly<D365Exception>(() => BuildFreshness.Check(artifacts, [dir.Combine("src")]));

        Assert.AreEqual("alm.build.stale", error.ErrorCode);
        Assert.AreEqual(older, error.Argument("output"));
        Assert.AreEqual(newest, error.Argument("source"));
    }

    [TestMethod]
    public void SourcesOlderOrEqual_Pass()
    {
        using var dir = new TempDir();
        var output = Touch(dir.Write("out/P.dll", "x"), _built);
        Touch(dir.Write("src/A.cs", "x"), _built);
        Touch(dir.Write("src/B.cs", "x"), _built.AddMinutes(-1));

        BuildFreshness.Check(new BuildArtifacts([new PluginAssemblyInput("P", output)], null), [dir.Combine("src")]);
    }

    [TestMethod]
    [DataRow("bin")]
    [DataRow("obj")]
    [DataRow("node_modules")]
    [DataRow("dist")]
    [DataRow(".git")]
    public void BuildAndToolFolders_AreNoSources(string folder)
    {
        using var dir = new TempDir();
        var output = Touch(dir.Write("out/P.dll", "x"), _built);
        Touch(dir.Write($"src/{folder}/new.cs", "x"), _built.AddMinutes(1));
        Touch(dir.Write("src/A.cs", "x"), _built.AddMinutes(-1));

        BuildFreshness.Check(new BuildArtifacts([new PluginAssemblyInput("P", output)], null), [dir.Combine("src")]);
    }

    [TestMethod]
    public void FolderNamesOnlyContainingSkippedNames_AreSources()
    {
        using var dir = new TempDir();
        var output = Touch(dir.Write("out/P.dll", "x"), _built);
        Touch(dir.Write("src/binder/new.cs", "x"), _built.AddMinutes(1));

        Assert.ThrowsExactly<D365Exception>(() => BuildFreshness.Check(new BuildArtifacts([new PluginAssemblyInput("P", output)], null), [dir.Combine("src")]));
    }

    [TestMethod]
    public void WebResourceOutputs_AreChecked()
    {
        using var dir = new TempDir();
        Touch(dir.Write("dist/registration-summary.json", Summary("acme_/a.js")), _built.AddMinutes(5));
        var script = Touch(dir.Write("dist/acme_/a.js", "x"), _built);
        Touch(dir.Write("src/a.ts", "x"), _built.AddMinutes(1));

        var error = Assert.ThrowsExactly<D365Exception>(() => BuildFreshness.Check(new BuildArtifacts([], dir.Combine("dist")), [dir.Combine("src")]));

        Assert.AreEqual(script, error.Argument("output"));
    }

    [TestMethod]
    public void NoOutputsOrNoSources_Pass()
    {
        using var dir = new TempDir();
        Touch(dir.Write("src/A.cs", "x"), _built);
        var output = Touch(dir.Write("out/P.dll", "x"), _built);

        BuildFreshness.Check(BuildArtifacts.None, [dir.Combine("src")]);
        BuildFreshness.Check(new BuildArtifacts([new PluginAssemblyInput("P", output)], null), []);
    }
}

[TestClass]
public sealed class MappedBinariesTests
{
    private static TempDir Solution()
    {
        var dir = new TempDir();
        dir.Write("src/PluginAssemblies/Acme.Plugins-B/Acme.Plugins.dll.data.xml", "<x/>");
        dir.Write("src/PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll", "exported-dll");
        dir.Write("src/PluginAssemblies/Other-C/Other.dll.data.xml", "<x/>");
        dir.Write("src/PluginAssemblies/Zeta-Z/Zeta.dll.data.xml", "<x/>");
        dir.Write("src/WebResources/acme_/a.js", "exported-a");
        dir.Write("src/WebResources/acme_/c.js.data.xml", "<x/>");
        dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"acme_/c.js\"},{\"webResourceName\":\"acme_/b.js\"},{\"webResourceName\":\"acme_/a.js\"}]}");
        dir.Write("dist/acme_/a.js", "exported-a");
        dir.Write("dist/acme_/c.js", "built-c");
        dir.Write("bin/Acme.Plugins.dll", "exported-dll");
        return dir;
    }

    private static BuildArtifacts Artifacts(TempDir dir) =>
        new([new PluginAssemblyInput("Zeta", dir.Combine("bin/Zeta.dll")), new PluginAssemblyInput("Acme.Plugins", dir.Combine("bin/Acme.Plugins.dll"))], dir.Combine("dist"));

    [TestMethod]
    public void Find_MatchesOnlyComponentsOfTheSolution_PluginsFirst_Ordered()
    {
        using var dir = Solution();

        var found = MappedBinaries.Find(dir.Combine("src"), Artifacts(dir));

        CollectionAssert.AreEqual(
            new[]
            {
                new MappedBinary("PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll", dir.Combine("bin/Acme.Plugins.dll")),
                new MappedBinary("PluginAssemblies/Zeta-Z/Zeta.dll", dir.Combine("bin/Zeta.dll")),
                new MappedBinary("WebResources/acme_/a.js", Path.Combine(dir.Combine("dist"), "acme_/a.js")),
                new MappedBinary("WebResources/acme_/c.js", Path.Combine(dir.Combine("dist"), "acme_/c.js")),
            },
            found.ToArray());
    }

    [TestMethod]
    public void Find_WithoutPluginFolder_FindsWebResourcesOnly()
    {
        using var dir = new TempDir();
        dir.Write("src/WebResources/w.js.data.xml", "<x/>");
        dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"w.js\"}]}");

        var found = MappedBinaries.Find(dir.Combine("src"), new BuildArtifacts([new PluginAssemblyInput("P", "/p.dll")], dir.Combine("dist")));

        CollectionAssert.AreEqual(new[] { new MappedBinary("WebResources/w.js", Path.Combine(dir.Combine("dist"), "w.js")) }, found.ToArray());
    }

    [TestMethod]
    public void ToMapping_TargetsAreRelativeToTheSolutionFolder()
    {
        using var dir = Solution();

        var entries = MappedBinaries.ToMapping(dir.Combine("src"), MappedBinaries.Find(dir.Combine("src"), Artifacts(dir)));

        CollectionAssert.AreEqual(
            new[]
            {
                new MappingEntry("PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll", "../bin/Acme.Plugins.dll"),
                new MappingEntry("PluginAssemblies/Zeta-Z/Zeta.dll", "../bin/Zeta.dll"),
                new MappingEntry("WebResources/acme_/a.js", "../dist/acme_/a.js"),
                new MappingEntry("WebResources/acme_/c.js", "../dist/acme_/c.js"),
            },
            entries.ToArray());
    }

    [TestMethod]
    public void Detach_RemovesExportedFilesEqualToTheBuild_AndKeepsDataXml()
    {
        using var dir = Solution();
        var source = dir.Combine("src");

        var removed = MappedBinaries.Detach(source, MappedBinaries.Find(source, Artifacts(dir)));

        CollectionAssert.AreEqual(new[] { "PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll", "WebResources/acme_/a.js" }, removed.ToArray());
        Assert.IsFalse(File.Exists(dir.Combine("src/WebResources/acme_/a.js")));
        Assert.IsFalse(File.Exists(dir.Combine("src/PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll")));
        Assert.IsTrue(File.Exists(dir.Combine("src/WebResources/acme_/c.js.data.xml")));
    }

    [TestMethod]
    public void Detach_ExportedFileDiffersFromTheBuild_FailsAndRemovesNothing()
    {
        using var dir = Solution();
        dir.Write("dist/acme_/a.js", "built-a-newer");
        dir.Write("bin/Acme.Plugins.dll", "built-dll-newer");
        var source = dir.Combine("src");

        var error = Assert.ThrowsExactly<D365Exception>(() => MappedBinaries.Detach(source, MappedBinaries.Find(source, Artifacts(dir))));

        Assert.AreEqual("alm.export.binaryMismatch", error.ErrorCode);
        Assert.AreEqual("PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll, WebResources/acme_/a.js", error.Argument("files"));
        Assert.IsTrue(File.Exists(dir.Combine("src/WebResources/acme_/a.js")));
    }

    [TestMethod]
    public void Detach_OneMismatch_KeepsTheEqualFileToo()
    {
        using var dir = Solution();
        dir.Write("dist/acme_/a.js", "built-a-newer");
        var source = dir.Combine("src");

        Assert.ThrowsExactly<D365Exception>(() => MappedBinaries.Detach(source, MappedBinaries.Find(source, Artifacts(dir))));

        Assert.IsTrue(File.Exists(dir.Combine("src/PluginAssemblies/Acme.Plugins-A/Acme.Plugins.dll")));
    }
}

[TestClass]
public sealed class FolderDiffTests
{
    [TestMethod]
    public void Compare_ListsAddedChangedRemoved_Ordered_WithoutKeepFiles()
    {
        using var dir = new TempDir();
        dir.Write("new/b.xml", "same");
        dir.Write("new/a/x.xml", "new");
        dir.Write("new/c.xml", "changed");
        dir.Write("new/.gitkeep", string.Empty);
        dir.Write("old/b.xml", "same");
        dir.Write("old/c.xml", "old");
        dir.Write("old/z.xml", "gone");
        dir.Write("old/sub/.gitkeep", string.Empty);

        var diff = FolderDiff.Compare(dir.Combine("new"), dir.Combine("old"));

        CollectionAssert.AreEqual(new[] { "a/x.xml" }, diff.Added.ToArray());
        CollectionAssert.AreEqual(new[] { "c.xml" }, diff.Changed.ToArray());
        CollectionAssert.AreEqual(new[] { "z.xml" }, diff.Removed.ToArray());
        Assert.IsFalse(diff.IsEmpty);
    }

    [TestMethod]
    public void Compare_OrdersOrdinally()
    {
        using var dir = new TempDir();
        dir.Write("new/b.xml", "1");
        dir.Write("new/B.xml", "1");
        dir.Write("new/a.xml", "1");

        var diff = FolderDiff.Compare(dir.Combine("new"), dir.Combine("missing"));

        CollectionAssert.AreEqual(new[] { "B.xml", "a.xml", "b.xml" }, diff.Added.ToArray());
        Assert.AreEqual(0, diff.Removed.Count);
    }

    [TestMethod]
    public void Compare_EqualFolders_IsEmpty()
    {
        using var dir = new TempDir();
        dir.Write("new/a.xml", "1");
        dir.Write("old/a.xml", "1");

        Assert.IsTrue(FolderDiff.Compare(dir.Combine("new"), dir.Combine("old")).IsEmpty);
    }

    [TestMethod]
    [DataRow(1, 0, 0)]
    [DataRow(0, 1, 0)]
    [DataRow(0, 0, 1)]
    [DataRow(1, 1, 0)]
    [DataRow(0, 1, 1)]
    public void IsEmpty_FalseForAnyEntry(int added, int changed, int removed)
    {
        static string[] Files(int count) => Enumerable.Repeat("f", count).ToArray();

        Assert.IsFalse(new FolderDiff(Files(added), Files(changed), Files(removed)).IsEmpty);
    }

    [TestMethod]
    public void Apply_MakesTheOldFolderEqual_AndKeepsKeepFiles()
    {
        using var dir = new TempDir();
        dir.Write("new/a/x.xml", "new");
        dir.Write("new/c.xml", "changed");
        dir.Write("old/c.xml", "old");
        dir.Write("old/z.xml", "gone");
        dir.Write("old/.gitkeep", string.Empty);
        var diff = FolderDiff.Compare(dir.Combine("new"), dir.Combine("old"));

        diff.Apply(dir.Combine("new"), dir.Combine("old"));

        Assert.AreEqual("new", File.ReadAllText(dir.Combine("old/a/x.xml")));
        Assert.AreEqual("changed", File.ReadAllText(dir.Combine("old/c.xml")));
        Assert.IsFalse(File.Exists(dir.Combine("old/z.xml")));
        Assert.IsTrue(File.Exists(dir.Combine("old/.gitkeep")));
        Assert.IsTrue(FolderDiff.Compare(dir.Combine("new"), dir.Combine("old")).IsEmpty);
    }
}
