// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using D365Tools.Mcp.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
[SupportedOSPlatform("linux")]
public sealed class MetadataDiskStoreTests
{
    private static readonly Uri Environment = new("https://example.invalid/");

    private DirectoryInfo _directory = null!;

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("d365tools-mcp-disk-");

    [TestCleanup]
    public void DeleteDirectory()
    {
        foreach (var file in _directory.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            if (file is DirectoryInfo)
            {
                File.SetUnixFileMode(file.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        _directory.Delete(recursive: true);
    }

    [TestMethod]
    public void WriteThenRead_KeepsTablesColumnsAndStamp()
    {
        var store = new MetadataDiskStore(_directory.FullName, "dev", Environment);
        var table = new TableInfo
        {
            Name = "account",
            DisplayName = "Account",
            EntitySet = "accounts",
            Columns = [new ColumnInfo { Name = "name", Type = "string", Id = Guid.Parse("00000000-0000-0000-0000-000000000001") }],
            Id = Guid.Parse("00000000-0000-0000-0000-000000000002"),
        };

        Assert.IsNull(store.Read());
        store.Write(new MetadataIndex([table], "stamp!1"));
        var read = store.Read()!;

        Assert.AreEqual("stamp!1", read.VersionStamp);
        var account = read.Table("account")!;
        Assert.AreEqual(("Account", "accounts", table.Id), (account.DisplayName, account.EntitySet, account.Id));
        Assert.AreEqual(table.Columns[0], account.Columns.Single());
        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
        Assert.IsFalse(File.Exists(store.FilePath + ".tmp"));
    }

    [TestMethod]
    public void FilePath_DependsOnProfileAndEnvironment_AndStaysInTheCacheFolder()
    {
        var store = new MetadataDiskStore(_directory.FullName, "dev", Environment);

        Assert.AreEqual(Path.Combine(_directory.FullName, "mcp-metadata"), Path.GetDirectoryName(store.FilePath));
        Assert.AreEqual(32 + ".json".Length, Path.GetFileName(store.FilePath).Length);
        Assert.AreEqual(store.FilePath, new MetadataDiskStore(_directory.FullName, "dev", Environment).FilePath);
        Assert.AreNotEqual(store.FilePath, new MetadataDiskStore(_directory.FullName, "test", Environment).FilePath);
        Assert.AreNotEqual(store.FilePath, new MetadataDiskStore(_directory.FullName, "dev", new Uri("https://other.invalid/")).FilePath);
        Assert.AreNotEqual(
            new MetadataDiskStore(_directory.FullName, "dev", new Uri("https://x.invalid/")).FilePath,
            new MetadataDiskStore(_directory.FullName, "devh", new Uri("ttps://x.invalid/")).FilePath);
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("""{"formatVersion":2,"versionStamp":"x","tables":[]}""")]
    public void Read_UnusableFile_IsIgnored(string content)
    {
        var store = new MetadataDiskStore(_directory.FullName, "dev", Environment);
        Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.WriteAllText(store.FilePath, content);

        Assert.IsNull(store.Read());
    }

    [TestMethod]
    public void Write_ReplacesTheFileThroughATemporaryOne()
    {
        var store = new MetadataDiskStore(_directory.FullName, "dev", Environment);
        store.Write(new MetadataIndex([], "first"));
        File.SetUnixFileMode(store.FilePath, UnixFileMode.UserRead);

        store.Write(new MetadataIndex([], "second"));

        Assert.AreEqual("second", store.Read()!.VersionStamp);
    }

    [TestMethod]
    public void Write_UnwritableDirectory_IsIgnored()
    {
        var store = new MetadataDiskStore(_directory.FullName, "dev", Environment);
        var folder = Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
        File.SetUnixFileMode(folder.FullName, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        store.Write(new MetadataIndex([], "x"));

        Assert.IsNull(store.Read());
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataDiskStore(null!, "dev", Environment));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataDiskStore(_directory.FullName, null!, Environment));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataDiskStore(_directory.FullName, "dev", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetadataDiskStore(_directory.FullName, "dev", Environment).Write(null!));
    }
}
