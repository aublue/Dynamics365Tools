// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class SolutionNormalizerTests
{
    [TestMethod]
    public void Normalize_MissingFolder_Fails()
    {
        using var temp = new TempDirectory();

        var error = Expect.Error(() => SolutionNormalizer.Normalize(temp.Combine("nope"), checkOnly: false), "solution.folder.notFound");

        Assert.AreEqual(temp.Combine("nope"), Expect.Argument(error, "path"));
    }

    [TestMethod]
    public void Normalize_HandMadeVariant_ProducesCanonicalFiles()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("variant-crlf/src", "src");

        var result = SolutionNormalizer.Normalize(folder, checkOnly: false);

        Assert.AreEqual(5, result.FilesChecked);
        Assert.AreEqual(5, result.Changed.Count);
        var solution = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(folder, "Other", "Solution.xml")));
        Assert.IsTrue(solution.StartsWith("﻿<?xml", System.StringComparison.Ordinal));
        Assert.IsFalse(solution.Contains('\r', System.StringComparison.Ordinal));
        Assert.IsTrue(solution.EndsWith("</ImportExportXml>", System.StringComparison.Ordinal));
        Assert.IsTrue(solution.Contains("<ImportExportXml xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" SolutionPackageVersion=\"9.1\" languagecode=\"1033\" version=\"9.1.0.643\">", System.StringComparison.Ordinal));
        Assert.IsTrue(solution.Contains("<EMailAddress xsi:nil=\"true\"></EMailAddress>", System.StringComparison.Ordinal));
        var lib = solution.IndexOf("spk_/lib.js", System.StringComparison.Ordinal);
        var main = solution.IndexOf("spk_/main.js", System.StringComparison.Ordinal);
        var plugin = solution.IndexOf("Contoso.Plugins,", System.StringComparison.Ordinal);
        Assert.IsTrue(lib < main && main < plugin);
    }

    [TestMethod]
    public void Normalize_SecondRun_ChangesNothing()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("variant-crlf/src", "src");
        SolutionNormalizer.Normalize(folder, checkOnly: false);

        var second = SolutionNormalizer.Normalize(folder, checkOnly: false);

        Assert.AreEqual(0, second.Changed.Count);
        Assert.AreEqual(5, second.FilesChecked);
    }

    [TestMethod]
    public void Check_ListsChangedFilesSorted_AndWritesNothing()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("variant-crlf/src", "src");
        var before = File.ReadAllBytes(Path.Combine(folder, "Other", "Solution.xml"));

        var result = SolutionNormalizer.Normalize(folder, checkOnly: true);

        CollectionAssert.AreEqual(
            new[]
            {
                "Other/Customizations.xml",
                "Other/Solution.xml",
                "PluginAssemblies/Contoso.Plugins-11111111-2222-3333-4444-555555555555/Contoso.Plugins.dll.data.xml",
                "WebResources/spk_/lib.js.data.xml",
                "WebResources/spk_/main.js.data.xml",
            },
            result.Changed.ToArray());
        CollectionAssert.AreEqual(before, File.ReadAllBytes(Path.Combine(folder, "Other", "Solution.xml")));
    }

    [TestMethod]
    public void Normalize_OnlyXmlFilesAreTouched_AnyDepthAnyCase()
    {
        using var temp = new TempDirectory();
        temp.WriteText("a/script.js", "var a = 1;\r\n");
        temp.WriteText("a/b/c/deep.xml", "<a/>");
        temp.WriteText("upper.XML", "<a/>");
        temp.WriteText("notes.xml.txt", "<a/>");

        var result = SolutionNormalizer.Normalize(temp.Path, checkOnly: false);

        CollectionAssert.AreEqual(new[] { "a/b/c/deep.xml", "upper.XML" }, result.Changed.ToArray());
        Assert.AreEqual("var a = 1;\r\n", File.ReadAllText(temp.Combine("a/script.js")));
        Assert.AreEqual("<a/>", File.ReadAllText(temp.Combine("notes.xml.txt")));
    }

    [TestMethod]
    public void Normalize_PacFixture_IsAFixedPoint_AfterTheFirstRun()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("minimal-solution/src", "src");

        var first = SolutionNormalizer.Normalize(folder, checkOnly: false);
        var second = SolutionNormalizer.Normalize(folder, checkOnly: true);

        Assert.AreEqual(3, first.FilesChecked);
        Assert.AreEqual(0, second.Changed.Count);
    }

    [TestMethod]
    public void Normalize_PacFixture_CustomizationsAlreadyCanonical()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("minimal-solution/src", "src");

        var result = SolutionNormalizer.Normalize(folder, checkOnly: true);

        Assert.IsFalse(result.Changed.Contains("Other/Customizations.xml"));
    }

    [TestMethod]
    public void Normalize_InvalidFile_FailsWithItsRelativePath()
    {
        using var temp = new TempDirectory();
        temp.WriteText("Other/Broken.xml", "<a>");

        var error = Expect.Error(() => SolutionNormalizer.Normalize(temp.Path, checkOnly: false), "solution.xml.invalid");

        Assert.AreEqual("Other/Broken.xml", Expect.Argument(error, "path"));
    }
}
