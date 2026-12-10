// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class SolutionVersionTests
{
    private const string Manifest = "<?xml version=\"1.0\"?>\r\n<ImportExportXml>\r\n  <SolutionManifest>\r\n    <!-- <Version>9.9.9.9</Version> -->\r\n    <UniqueName>S</UniqueName>\r\n    <Publisher><Version>7.7.7.7</Version></Publisher>\r\n    <Version>1.2.3.4</Version>\r\n  </SolutionManifest>\r\n</ImportExportXml>";

    [TestMethod]
    [DataRow("1.2.3.4", 1, 2, 3, 4)]
    [DataRow("0.0.0.0", 0, 0, 0, 0)]
    [DataRow("10.020.3.2147483647", 10, 20, 3, int.MaxValue)]
    public void Parse_Valid(string text, int major, int minor, int build, int revision)
    {
        Assert.AreEqual(new SolutionVersion(major, minor, build, revision), SolutionVersion.Parse(text));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1")]
    [DataRow("1.2.3")]
    [DataRow("1.2.3.4.5")]
    [DataRow("1.2.3.x")]
    [DataRow("1.2.3.")]
    [DataRow("1.2.-3.4")]
    [DataRow("+1.2.3.4")]
    [DataRow("1. 2.3.4")]
    [DataRow("1.2.3.2147483648")]
    [DataRow("x.2.3.4")]
    [DataRow("1.x.3.4")]
    [DataRow("1.2.x.4")]
    public void Parse_Invalid_ReportsTheValue(string text)
    {
        var error = Expect.Error(() => SolutionVersion.Parse(text), "solution.version.invalid");

        Assert.AreEqual(text, Expect.Argument(error, "value"));
    }

    [TestMethod]
    [DataRow(VersionPart.Major, "2.0.0.0")]
    [DataRow(VersionPart.Minor, "1.3.0.0")]
    [DataRow(VersionPart.Build, "1.2.4.0")]
    [DataRow(VersionPart.Revision, "1.2.3.5")]
    public void Bump_IncreasesOnePartAndResetsTheRest(VersionPart part, string expected)
    {
        Assert.AreEqual(expected, new SolutionVersion(1, 2, 3, 4).Bump(part).ToString());
    }

    [TestMethod]
    [DataRow(VersionPart.Major)]
    [DataRow(VersionPart.Minor)]
    [DataRow(VersionPart.Build)]
    [DataRow(VersionPart.Revision)]
    public void Bump_AtTheLimit_Fails(VersionPart part)
    {
        var limit = new SolutionVersion(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);

        Expect.Error(() => limit.Bump(part), "solution.version.invalid");
    }

    [TestMethod]
    public void ToString_UsesDotsAndNoCulture()
    {
        Assert.AreEqual("1.22.333.4444", new SolutionVersion(1, 22, 333, 4444).ToString());
    }

    private static TempDirectory Setup(string content, bool bom = false)
    {
        var temp = new TempDirectory();
        temp.WriteText("Other/Solution.xml", content, bom);
        return temp;
    }

    private static string ManifestFile(TempDirectory temp) => temp.Combine("Other/Solution.xml");

    [TestMethod]
    public void SetVersion_ChangesOnlyTheManifestVersion_KeepsEverythingElse()
    {
        using var temp = Setup(Manifest);
        var folder = temp.Path;
        var file = ManifestFile(temp);

        var change = SolutionManifest.SetVersion(folder, new SolutionVersion(2, 0, 0, 7));

        Assert.AreEqual("1.2.3.4", change.Previous.ToString());
        Assert.AreEqual("2.0.0.7", change.Current.ToString());
        Assert.AreEqual(Manifest.Replace("<Version>1.2.3.4</Version>", "<Version>2.0.0.7</Version>", System.StringComparison.Ordinal), File.ReadAllText(file));
    }

    [TestMethod]
    public void SetVersion_KeepsAByteOrderMark_AndWritesNoneWhenThereWasNone()
    {
        using var withBom = Setup(Manifest, bom: true);
        using var without = Setup(Manifest);
        var folderA = withBom.Path;
        var fileA = ManifestFile(withBom);
        var folderB = without.Path;
        var fileB = ManifestFile(without);

        SolutionManifest.SetVersion(folderA, new SolutionVersion(2, 0, 0, 0));
        SolutionManifest.SetVersion(folderB, new SolutionVersion(2, 0, 0, 0));

        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'<' }, File.ReadAllBytes(fileA)[..4]);
        Assert.AreEqual((byte)'<', File.ReadAllBytes(fileB)[0]);
        Assert.AreEqual(Manifest.Length + 3, File.ReadAllBytes(fileA).Length);
    }

    [TestMethod]
    public void BumpVersion_UsesTheCurrentVersion()
    {
        using var temp = Setup(Manifest);
        var folder = temp.Path;
        var file = ManifestFile(temp);

        var change = SolutionManifest.BumpVersion(folder, VersionPart.Build);

        Assert.AreEqual("1.2.4.0", change.Current.ToString());
        StringAssert.Contains(File.ReadAllText(file), "<Version>1.2.4.0</Version>", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void BumpVersion_WhitespaceAroundTheVersion_IsTrimmed()
    {
        using var temp = Setup(Manifest.Replace("<Version>1.2.3.4</Version>", "<Version> 1.2.3.4\n</Version>", System.StringComparison.Ordinal));
        var folder = temp.Path;
        var file = ManifestFile(temp);

        SolutionManifest.BumpVersion(folder, VersionPart.Revision);

        StringAssert.Contains(File.ReadAllText(file), "<Version>1.2.3.5</Version>", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Edit_RealPacManifest_ChangesOnlyTheVersion()
    {
        using var temp = new TempDirectory();
        var folder = temp.CopyFixture("minimal-solution/src", "src");
        var path = Path.Combine(folder, "Other", "Solution.xml");
        var before = Encoding.UTF8.GetString(File.ReadAllBytes(path));

        SolutionManifest.SetVersion(folder, new SolutionVersion(3, 1, 4, 1));

        Assert.AreEqual(before.Replace("<Version>1.0.0.0</Version>", "<Version>3.1.4.1</Version>", System.StringComparison.Ordinal), Encoding.UTF8.GetString(File.ReadAllBytes(path)));
    }

    [TestMethod]
    public void Edit_MissingManifest_Fails()
    {
        using var temp = new TempDirectory();

        var error = Expect.Error(() => SolutionManifest.SetVersion(temp.Path, new SolutionVersion(1, 0, 0, 0)), "solution.manifest.notFound");

        Assert.AreEqual(Path.Combine(temp.Path, "Other", "Solution.xml"), Expect.Argument(error, "path"));
    }

    [TestMethod]
    [DataRow("<ImportExportXml><SolutionManifest><UniqueName>S</UniqueName></SolutionManifest></ImportExportXml>")]
    [DataRow("<ImportExportXml><SolutionManifest><Version></Version></SolutionManifest></ImportExportXml>")]
    [DataRow("<ImportExportXml><SolutionManifest><Version/></SolutionManifest></ImportExportXml>")]
    [DataRow("<ImportExportXml><SolutionManifest>\n  <Version></Version>\n</SolutionManifest></ImportExportXml>")]
    [DataRow("<ImportExportXml><Version>1.0.0.0</Version><SolutionManifest/></ImportExportXml>")]
    [DataRow("<ImportExportXml><SolutionManifest><Other><Version>1.0.0.0</Version></Other></SolutionManifest></ImportExportXml>")]
    public void Edit_ManifestWithoutAVersion_Fails(string xml)
    {
        using var temp = Setup(xml);
        var folder = temp.Path;

        Expect.Error(() => SolutionManifest.SetVersion(folder, new SolutionVersion(1, 0, 0, 0)), "solution.manifest.versionMissing");
    }

    [TestMethod]
    public void Edit_VersionInTheManifestIsNotFourNumbers_Fails()
    {
        using var temp = Setup(Manifest.Replace("1.2.3.4", "one", System.StringComparison.Ordinal));
        var folder = temp.Path;

        Expect.Error(() => SolutionManifest.BumpVersion(folder, VersionPart.Major), "solution.version.invalid");
    }

    [TestMethod]
    public void Edit_MalformedManifest_Fails_AndLeavesTheFileAlone()
    {
        using var temp = Setup("<ImportExportXml><SolutionManifest>");
        var folder = temp.Path;
        var file = ManifestFile(temp);

        Expect.Error(() => SolutionManifest.SetVersion(folder, new SolutionVersion(1, 0, 0, 0)), "solution.xml.invalid");

        Assert.AreEqual("<ImportExportXml><SolutionManifest>", File.ReadAllText(file));
    }
}
