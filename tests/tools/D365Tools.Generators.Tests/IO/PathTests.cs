// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Generators.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.IO;

[TestClass]
public sealed class PathTests
{
    [TestMethod]
    [DataRow("src/**/*.cs", "src/A.cs", true)]
    [DataRow("src/**/*.cs", "src/a/b/A.cs", true)]
    [DataRow("src/**/*.cs", "src/A.csx", false)]
    [DataRow("src/**/*.cs", "other/src/A.cs", false)]
    [DataRow("**/*.ts", "a.ts", true)]
    [DataRow("**/*.ts", "a/b.ts", true)]
    [DataRow("*.ts", "a/b.ts", false)]
    [DataRow("src/**", "src/a/b.ts", true)]
    [DataRow("src/**", "srcx/b.ts", false)]
    [DataRow("a?.ts", "ab.ts", true)]
    [DataRow("a?.ts", "a/.ts", false)]
    [DataRow("a?.ts", "abc.ts", false)]
    [DataRow("a.ts", "abts", false)]
    [DataRow("A.ts", "a.ts", false)]
    [DataRow("(x).ts", "(x).ts", true)]
    public void Glob_Matches(string pattern, string path, bool expected)
    {
        Assert.AreEqual(expected, new GlobPattern(pattern).IsMatch(path));
    }

    [TestMethod]
    [DataRow("a/b", true)]
    [DataRow(".", true)]
    [DataRow("", true)]
    [DataRow("a/../b", true)]
    [DataRow("..", false)]
    [DataRow("../x", false)]
    [DataRow("a/../../x", false)]
    [DataRow("/etc", false)]
    [DataRow("..x", true)]
    public void StaysInside_RejectsPathsOutsideTheRoot(string relative, bool expected)
    {
        Assert.AreEqual(expected, RelativePath.StaysInside("/work/project", relative));
    }

    [TestMethod]
    [DataRow("generated/ts/", "generated/ts")]
    [DataRow("./generated//ts", "generated/ts")]
    [DataRow(".", ".")]
    public void Normalize_RemovesDotsAndSeparators(string relative, string expected)
    {
        Assert.AreEqual(expected, RelativePath.Normalize("/work", relative));
    }

    [TestMethod]
    public void Combine_RootDirectory_ReturnsFileNameOnly()
    {
        Assert.AreEqual("a.ts", RelativePath.Combine(".", "a.ts"));
        Assert.AreEqual("out/a.ts", RelativePath.Combine("out", "a.ts"));
    }

    [TestMethod]
    public void From_ReturnsSlashSeparatedRelativePath()
    {
        Assert.AreEqual("a/b.txt", RelativePath.From("/work", "/work/a/b.txt"));
        Assert.AreEqual("/work/a/b.txt", RelativePath.Resolve("/work", "a/./b.txt"));
    }
}
