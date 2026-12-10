// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class ZipNormalizerTests
{
    private static byte[] Zip(DateTimeOffset time, params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
                entry.LastWriteTime = time;
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static List<ZipArchiveEntry> Entries(byte[] zip) => [.. new ZipArchive(new MemoryStream(zip)).Entries];

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    [TestMethod]
    public void Normalize_SetsFixedTime_OnEveryEntry()
    {
        var zip = Zip(new DateTimeOffset(2026, 12, 9, 22, 57, 31, TimeSpan.Zero), ("a.txt", "a"), ("b/c.txt", "c"));

        var entries = Entries(ZipNormalizer.Normalize(zip, "x.zip"));

        Assert.IsTrue(entries.All(entry => entry.LastWriteTime.DateTime == new DateTime(1980, 1, 1)));
        Assert.AreEqual(new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero), ZipNormalizer.FixedTime);
    }

    [TestMethod]
    public void Normalize_KeepsContent_AndNames()
    {
        var zip = Zip(DateTimeOffset.UtcNow, ("solution.xml", "<a/>"), ("WebResources/x.js", "var x;"), ("empty.txt", string.Empty));

        var entries = Entries(ZipNormalizer.Normalize(zip, "x.zip")).ToDictionary(entry => entry.FullName, entry => new StreamReader(entry.Open()).ReadToEnd());

        CollectionAssert.AreEquivalent(new[] { "solution.xml", "WebResources/x.js", "empty.txt" }, entries.Keys.ToArray());
        Assert.AreEqual("<a/>", entries["solution.xml"]);
        Assert.AreEqual("var x;", entries["WebResources/x.js"]);
        Assert.AreEqual(string.Empty, entries["empty.txt"]);
    }

    [TestMethod]
    public void Normalize_OrdersContentTypesFirst_ThenByOrdinalName()
    {
        var zip = Zip(DateTimeOffset.UtcNow, ("b.xml", "1"), ("[Content_Types].xml", "2"), ("B.xml", "3"), ("a/z.xml", "4"), ("a.xml", "5"));

        var names = Entries(ZipNormalizer.Normalize(zip, "x.zip")).Select(entry => entry.FullName).ToArray();

        CollectionAssert.AreEqual(new[] { "[Content_Types].xml", "B.xml", "a.xml", "a/z.xml", "b.xml" }, names);
    }

    [TestMethod]
    public void Normalize_DifferentTimesAndOrder_GiveIdenticalBytes()
    {
        var first = Zip(new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero), ("a.xml", "<a/>"), ("b.js", "x"));
        var second = Zip(new DateTimeOffset(2030, 5, 6, 7, 8, 10, TimeSpan.Zero), ("b.js", "x"), ("a.xml", "<a/>"));

        Assert.AreNotEqual(Hash(first), Hash(second));
        Assert.AreEqual(Hash(ZipNormalizer.Normalize(first, "a")), Hash(ZipNormalizer.Normalize(second, "b")));
    }

    [TestMethod]
    public void Normalize_IsIdempotent()
    {
        var once = ZipNormalizer.Normalize(Zip(DateTimeOffset.UtcNow, ("b", "1"), ("a", "2")), "x.zip");

        CollectionAssert.AreEqual(once, ZipNormalizer.Normalize(once, "x.zip"));
    }

    [TestMethod]
    public void Normalize_FixesTheEntryAttributes()
    {
        var entries = Entries(ZipNormalizer.Normalize(Zip(DateTimeOffset.UtcNow, ("a", "1")), "x.zip"));

        Assert.AreEqual(unchecked((int)0x81A40000), entries[0].ExternalAttributes);
    }

    [TestMethod]
    public void Normalize_DirectoryEntries_AreKept()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("dir/");
            archive.CreateEntry("dir/f.txt");
        }

        var names = Entries(ZipNormalizer.Normalize(stream.ToArray(), "x.zip")).Select(entry => entry.FullName).ToArray();

        CollectionAssert.AreEqual(new[] { "dir/", "dir/f.txt" }, names);
    }

    [TestMethod]
    public void Normalize_NotAZip_FailsWithThePath()
    {
        var error = Expect.Error(() => ZipNormalizer.Normalize(Encoding.UTF8.GetBytes("not a zip"), "some.zip"), "solution.zip.invalid");

        Assert.AreEqual("some.zip", Expect.Argument(error, "path"));
    }

    [TestMethod]
    public void Normalize_S5FixtureZips_KeepTheirMembers_AndBecomeReproducible()
    {
        foreach (var name in new[] { "MinimalSpike.zip", "MinimalSpike_managed.zip" })
        {
            var original = File.ReadAllBytes(Fixtures.Path("minimal-solution/" + name));

            var normalized = ZipNormalizer.Normalize(original, name);

            var before = Entries(original).ToDictionary(entry => entry.FullName, entry => new StreamReader(entry.Open()).ReadToEnd());
            var after = Entries(normalized).ToDictionary(entry => entry.FullName, entry => new StreamReader(entry.Open()).ReadToEnd());
            CollectionAssert.AreEquivalent(before.Keys.ToArray(), after.Keys.ToArray());
            Assert.IsTrue(before.All(pair => after[pair.Key] == pair.Value));
            Assert.AreEqual("[Content_Types].xml", Entries(normalized)[0].FullName);
            Assert.IsTrue(Entries(normalized).All(entry => entry.LastWriteTime.DateTime == new DateTime(1980, 1, 1)));
            CollectionAssert.AreEqual(normalized, ZipNormalizer.Normalize(normalized, name));
        }
    }

    [TestMethod]
    public void NormalizeFile_RewritesTheFile_AndReportsNoChangeAfterwards()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("s.zip");
        File.WriteAllBytes(path, Zip(DateTimeOffset.UtcNow, ("b", "1"), ("a", "2")));

        Assert.IsTrue(ZipNormalizer.NormalizeFile(path, checkOnly: false));
        var written = File.ReadAllBytes(path);

        Assert.IsFalse(ZipNormalizer.NormalizeFile(path, checkOnly: false));
        Assert.IsFalse(ZipNormalizer.NormalizeFile(path, checkOnly: true));
        CollectionAssert.AreEqual(written, File.ReadAllBytes(path));
    }

    [TestMethod]
    public void NormalizeFile_CheckOnly_ReportsButWritesNothing()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("s.zip");
        var original = Zip(DateTimeOffset.UtcNow, ("b", "1"), ("a", "2"));
        File.WriteAllBytes(path, original);

        Assert.IsTrue(ZipNormalizer.NormalizeFile(path, checkOnly: true));

        CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
    }

    [TestMethod]
    public void NormalizeFile_MissingFile_Fails()
    {
        using var temp = new TempDirectory();

        var error = Expect.Error(() => ZipNormalizer.NormalizeFile(temp.Combine("none.zip"), checkOnly: false), "solution.file.notFound");

        Assert.AreEqual(temp.Combine("none.zip"), Expect.Argument(error, "path"));
    }
}
