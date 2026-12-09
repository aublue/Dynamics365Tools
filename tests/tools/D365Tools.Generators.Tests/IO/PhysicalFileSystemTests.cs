// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Linq;
using D365Tools.Generators.IO;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.IO;

[TestClass]
public sealed class PhysicalFileSystemTests
{
    private readonly PhysicalFileSystem _fileSystem = new();

    [TestMethod]
    public void WriteAllText_CreatesDirectoriesAndWritesUtf8WithoutBom()
    {
        using var temp = new TempDirectory();
        var path = temp.File("a/b/c.txt");

        _fileSystem.WriteAllText(path, "ä\n");

        CollectionAssert.AreEqual(new byte[] { 0xC3, 0xA4, 0x0A }, File.ReadAllBytes(path));
        Assert.IsTrue(_fileSystem.FileExists(path));
        Assert.AreEqual("ä\n", _fileSystem.ReadAllText(path));
    }

    [TestMethod]
    public void ReadAllText_KeepsByteOrderMarkAndLineEndings()
    {
        using var temp = new TempDirectory();
        var path = temp.File("bom.txt");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\r', (byte)'\n']);

        Assert.AreEqual("﻿x\r\n", _fileSystem.ReadAllText(path));
    }

    [TestMethod]
    public void EnumerateFiles_IsRecursiveAndEmptyForMissingDirectories()
    {
        using var temp = new TempDirectory();
        temp.Write("x/1.txt", string.Empty);
        temp.Write("x/y/2.txt", string.Empty);

        var files = _fileSystem.EnumerateFiles(temp.File("x")).Select(path => RelativePath.From(temp.Path, path)).Order().ToArray();

        CollectionAssert.AreEqual(new[] { "x/1.txt", "x/y/2.txt" }, files);
        Assert.IsEmpty(_fileSystem.EnumerateFiles(temp.File("missing")));
    }

    [TestMethod]
    public void DeleteFile_RemovesTheFile()
    {
        using var temp = new TempDirectory();
        temp.Write("gone.txt", string.Empty);

        _fileSystem.DeleteFile(temp.File("gone.txt"));

        Assert.IsFalse(_fileSystem.FileExists(temp.File("gone.txt")));
    }
}
