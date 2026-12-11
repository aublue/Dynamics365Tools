// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class RepositoryRibbonTests
{
    [TestMethod]
    public void ReadAndWrite_UseTheTableFolder_AndNormalize()
    {
        using var temp = new TempDirectory();
        temp.WriteText("src/Entities/acme_Thing/Entity.xml", "<Entity />");
        var path = temp.WriteText("src/Entities/acme_Thing/RibbonDiff.xml", RibbonDiffTests.Valid.Replace("acme.other.Button", "acme.second.Button", System.StringComparison.Ordinal), bom: true);
        var folder = temp.Combine("src");

        var ribbon = RepositoryRibbon.Read(folder, "ACME_THING");
        var written = RepositoryRibbon.Write(folder, "acme_thing", RibbonDiff.Parse(RibbonDiffTests.Valid.Replace("\n", "\r\n", System.StringComparison.Ordinal)));

        Assert.AreEqual(1, ribbon.Summary.CustomActions);
        Assert.AreEqual(new RibbonWrite(path, true), written);
        Assert.AreEqual(new RibbonWrite(path, false), RepositoryRibbon.Write(folder, "acme_thing", RibbonDiff.Parse(RibbonDiffTests.Valid), check: true));
        var bytes = File.ReadAllBytes(path);
        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.IsFalse(text.Contains('\r', System.StringComparison.Ordinal));
        StringAssert.Contains(text, "<Button Command=\"acme.hello.Command\" Id=\"acme.hello.Button\"");
        StringAssert.Contains(text, "acme.other.Button");
    }

    [TestMethod]
    public void PathOf_MissingFolderTableOrFile_Fails()
    {
        using var temp = new TempDirectory();

        Expect.Error(() => RepositoryRibbon.PathOf(temp.Combine("missing"), "acme_thing"), "solution.folder.notFound");
        var error = Expect.Error(() => RepositoryRibbon.PathOf(temp.Path, "acme_thing"), "customizing.repository.tableNotFound");
        Assert.AreEqual("acme_thing", Expect.Argument(error, "table"));
        Assert.AreEqual(temp.Path, Expect.Argument(error, "path"));

        temp.WriteText("Entities/acme_Thing/Entity.xml", "<Entity />");
        Expect.Error(() => RepositoryRibbon.PathOf(temp.Path, "acme_thing"), "customizing.repository.tableNotFound");
        Expect.Error(() => RepositoryRibbon.PathOf(temp.Path, "acme_other"), "customizing.repository.tableNotFound");
    }
}
