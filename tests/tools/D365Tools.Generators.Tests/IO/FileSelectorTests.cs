// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.IO;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.IO;

[TestClass]
public sealed class FileSelectorTests
{
    private static string[] Select(string[] globs, params string[] excluded)
    {
        var fileSystem = new InMemoryFileSystem()
            .With("src/A.cs", string.Empty)
            .With("src/A.test.cs", string.Empty)
            .With("src/bin/B.cs", string.Empty)
            .With("src/obj/B.cs", string.Empty)
            .With("node_modules/x/C.cs", string.Empty)
            .With(".git/D.cs", string.Empty)
            .With("src/bin", string.Empty)
            .With("out/gen/E.cs", string.Empty)
            .With("out/general/F.cs", string.Empty);
        return new FileSelector(fileSystem)
            .Select(InMemoryFileSystem.Root, globs, excluded)
            .Select(path => RelativePath.From(InMemoryFileSystem.Root, path))
            .Order(System.StringComparer.Ordinal)
            .ToArray();
    }

    [TestMethod]
    public void Select_SkipsBuildAndToolFolders()
    {
        CollectionAssert.AreEqual(
            new[] { "out/gen/E.cs", "out/general/F.cs", "src/A.cs", "src/A.test.cs", "src/bin" },
            Select(["**"]));
    }

    [TestMethod]
    public void Select_AppliesExcludeGlobs()
    {
        CollectionAssert.AreEqual(new[] { "src/A.cs" }, Select(["src/**/*.cs", "!**/*.test.cs"]));
    }

    [TestMethod]
    [DataRow("out/gen")]
    [DataRow("out/gen/")]
    public void Select_SkipsExcludedDirectories(string excluded)
    {
        CollectionAssert.AreEqual(new[] { "out/general/F.cs" }, Select(["out/**"], excluded));
    }

    [TestMethod]
    public void Select_WithoutIncludes_ReturnsNothing()
    {
        Assert.IsEmpty(Select(["!src/**"]));
    }
}
