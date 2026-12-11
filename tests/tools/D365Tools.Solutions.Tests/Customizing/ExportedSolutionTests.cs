// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class ExportedSolutionTests
{
    private const string Solution =
        """
        <ImportExportXml version="9.1"><SolutionManifest><UniqueName>AcmeDev</UniqueName><Version>1.0.0.0</Version>
        <RootComponents>
          <RootComponent type="1" schemaName="acme_thing" behavior="0" />
          <RootComponent type="1" schemaName="acme_other" behavior="0" />
          <RootComponent type="9" schemaName="acme_color" behavior="0" />
          <RootComponent type="61" schemaName="acme_/hello.js" behavior="0" />
        </RootComponents>
        <MissingDependencies><MissingDependency /></MissingDependencies></SolutionManifest></ImportExportXml>
        """;

    private const string Customizations =
        """
        <ImportExportXml>
          <Entities>
            <Entity>
              <Name LocalizedName="Thing">acme_Thing</Name>
              <EntityInfo><entity Name="acme_Thing"><attributes>
                <attribute PhysicalName="acme_Name"><LogicalName>acme_name</LogicalName></attribute>
                <attribute PhysicalName="acme_Size"><LogicalName>acme_size</LogicalName><optionset Name="acme_thing_acme_size"><options>
                  <option value="1"><labels /></option><option value="2" ExternalValue="old"><labels /></option></options></optionset></attribute>
              </attributes></entity></EntityInfo>
              <FormXml><forms /></FormXml>
              <SavedQueries />
              <RibbonDiffXml><CustomActions /><Templates /><CommandDefinitions /><RuleDefinitions /><LocLabels /></RibbonDiffXml>
            </Entity>
            <Entity><Name>acme_Other</Name><EntityInfo /></Entity>
          </Entities>
          <Roles><Role /></Roles>
          <EntityRelationships><EntityRelationship Name="r" /></EntityRelationships>
          <optionsets>
            <optionset Name="acme_color"><options><option value="10"><labels /></option></options></optionset>
            <optionset Name="acme_other" />
          </optionsets>
          <Languages><Language>1033</Language></Languages>
        </ImportExportXml>
        """;

    private static byte[] Exported() =>
        RibbonDiffTests.Zip("solution.xml", Solution, "customizations.xml", Customizations, "[Content_Types].xml", "<Types />");

    private static (XElement Solution, XElement Customizations, string ContentTypes) Open(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        string Read(string name)
        {
            using var reader = new StreamReader(archive.GetEntry(name)!.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }

        CollectionAssert.AreEquivalent(new[] { "solution.xml", "customizations.xml", "[Content_Types].xml" }, archive.Entries.Select(entry => entry.FullName).ToArray());
        return (XElement.Parse(Read("solution.xml")), XElement.Parse(Read("customizations.xml")), Read("[Content_Types].xml"));
    }

    private static string[] RootComponents(XElement solution) =>
        [.. solution.Descendants("RootComponent").Select(component => component.Attribute("type")!.Value + ":" + component.Attribute("schemaName")!.Value)];

    [TestMethod]
    public void Read_ExposesUniqueNameAndRibbon()
    {
        var solution = ExportedSolution.Read(Exported());

        Assert.AreEqual("AcmeDev", solution.UniqueName);
        StringAssert.StartsWith(solution.RibbonOf("ACME_THING"), "<RibbonDiffXml>");
    }

    [TestMethod]
    public void RibbonOf_TableWithoutRibbonOrMissing_Fails()
    {
        var solution = ExportedSolution.Read(Exported());

        Expect.Error(() => solution.RibbonOf("acme_other"), "customizing.solution.componentMissing");
        var error = Expect.Error(() => solution.RibbonOf("account"), "customizing.solution.componentMissing");
        Assert.AreEqual("account", Expect.Argument(error, "component"));
        Assert.AreEqual("AcmeDev", Expect.Argument(error, "solution"));
    }

    [TestMethod]
    public void ForRibbon_KeepsOnlyTheTableShellWithTheNewRibbon()
    {
        var ribbon = RibbonDiff.Parse(RibbonDiffTests.Valid);

        var (solution, customizations, contentTypes) = Open(ExportedSolution.Read(Exported()).ForRibbon("acme_thing", ribbon));

        CollectionAssert.AreEqual(new[] { "1:acme_thing" }, RootComponents(solution));
        Assert.IsFalse(solution.Descendants("MissingDependency").Any());
        var entity = customizations.Element("Entities")!.Elements("Entity").Single();
        CollectionAssert.AreEqual(new[] { "Name", "EntityInfo", "RibbonDiffXml" }, entity.Elements().Select(part => part.Name.LocalName).ToArray());
        Assert.IsFalse(entity.Descendants("attribute").Any());
        StringAssert.Contains(entity.Element("RibbonDiffXml")!.ToString(), "acme.hello.Button");
        Assert.IsFalse(customizations.Element("Roles")!.HasElements);
        Assert.IsFalse(customizations.Element("EntityRelationships")!.HasElements);
        Assert.IsFalse(customizations.Element("optionsets")!.HasElements);
        Assert.AreEqual("1033", customizations.Element("Languages")!.Value);
        Assert.AreEqual("<Types />", contentTypes);
    }

    [TestMethod]
    public void ForRibbon_TableWithoutRibbon_GetsOne()
    {
        var (_, customizations, _) = Open(ExportedSolution.Read(Exported()).ForRibbon("acme_other", RibbonDiff.Parse(RibbonDiffTests.Valid)));

        Assert.AreEqual(1, customizations.Descendants("RibbonDiffXml").Count());
    }

    [TestMethod]
    public void ForRibbon_UnknownTable_Fails() =>
        Expect.Error(() => ExportedSolution.Read(Exported()).ForRibbon("account", RibbonDiff.Parse(RibbonDiffTests.Valid)), "customizing.solution.componentMissing");

    [TestMethod]
    public void ForExternalValues_LocalChoice_KeepsOnlyThatColumn()
    {
        var target = new ChoiceTarget("acme_thing", "acme_size", null);

        var (solution, customizations, _) = Open(ExportedSolution.Read(Exported()).ForExternalValues(target, new Dictionary<int, string> { [1] = "S", [2] = string.Empty }));

        CollectionAssert.AreEqual(new[] { "1:acme_thing" }, RootComponents(solution));
        var attribute = customizations.Descendants("attribute").Single();
        Assert.AreEqual("acme_size", attribute.Element("LogicalName")!.Value);
        CollectionAssert.AreEqual(new[] { "S", string.Empty }, attribute.Descendants("option").Select(option => option.Attribute("ExternalValue")!.Value).ToArray());
        Assert.IsFalse(customizations.Element("optionsets")!.HasElements);
        Assert.AreEqual("acme_thing.acme_size", target.Name);
    }

    [TestMethod]
    public void ForExternalValues_GlobalChoice_KeepsOnlyThatChoice()
    {
        var target = new ChoiceTarget(null, null, "ACME_COLOR");

        var (solution, customizations, _) = Open(ExportedSolution.Read(Exported()).ForExternalValues(target, new Dictionary<int, string> { [10] = "R" }));

        CollectionAssert.AreEqual(new[] { "9:acme_color" }, RootComponents(solution));
        Assert.IsFalse(customizations.Element("Entities")!.HasElements);
        var optionSet = customizations.Element("optionsets")!.Elements().Single();
        Assert.AreEqual("acme_color", optionSet.Attribute("Name")!.Value);
        Assert.AreEqual("R", optionSet.Descendants("option").Single().Attribute("ExternalValue")!.Value);
        Assert.AreEqual("ACME_COLOR", target.Name);
    }

    [TestMethod]
    public void ForExternalValues_UnknownOption_Fails()
    {
        var error = Expect.Error(
            () => ExportedSolution.Read(Exported()).ForExternalValues(new ChoiceTarget("acme_thing", "acme_size", null), new Dictionary<int, string> { [3] = "x" }),
            "customizing.option.unknown");

        Assert.AreEqual("3", Expect.Argument(error, "value"));
        Assert.AreEqual("acme_thing.acme_size", Expect.Argument(error, "choice"));
    }

    [TestMethod]
    [DataRow("acme_thing", "acme_missing", null, "acme_thing.acme_missing")]
    [DataRow("account", "name", null, "account")]
    [DataRow(null, null, "acme_missing", "acme_missing")]
    public void ForExternalValues_ChoiceNotInSolution_Fails(string? table, string? column, string? optionSet, string component)
    {
        var error = Expect.Error(
            () => ExportedSolution.Read(Exported()).ForExternalValues(new ChoiceTarget(table, column, optionSet), new Dictionary<int, string> { [1] = "x" }),
            "customizing.solution.componentMissing");

        Assert.AreEqual(component, Expect.Argument(error, "component"));
    }

    [TestMethod]
    [DataRow("customizations.xml")]
    [DataRow("solution.xml")]
    [DataRow("[Content_Types].xml")]
    public void Read_MissingPart_Fails(string part)
    {
        var parts = new Dictionary<string, string> { ["solution.xml"] = Solution, ["customizations.xml"] = Customizations, ["[Content_Types].xml"] = "<Types />" };
        parts.Remove(part);

        var error = Expect.Error(() => ExportedSolution.Read(RibbonDiffTests.Zip([.. parts.SelectMany(pair => new[] { pair.Key, pair.Value })])), "customizing.solution.zipInvalid");

        Assert.AreEqual(part, Expect.Argument(error, "part"));
    }

    [TestMethod]
    public void Read_BrokenXmlOrNoZip_Fails()
    {
        var error = Expect.Error(() => ExportedSolution.Read(RibbonDiffTests.Zip("solution.xml", "<a>", "customizations.xml", Customizations, "[Content_Types].xml", "<Types />")), "customizing.solution.zipInvalid");
        Assert.AreEqual("solution.xml", Expect.Argument(error, "part"));

        Assert.AreEqual("zip", Expect.Argument(Expect.Error(() => ExportedSolution.Read([1, 2]), "customizing.solution.zipInvalid"), "part"));
    }

    [TestMethod]
    public void Read_WithoutManifestNameOrEntities_HasEmptyNameAndNoTables()
    {
        var solution = ExportedSolution.Read(RibbonDiffTests.Zip("solution.xml", "<ImportExportXml />", "customizations.xml", "<ImportExportXml />", "[Content_Types].xml", "<Types />"));

        Assert.AreEqual(string.Empty, solution.UniqueName);
        Expect.Error(() => solution.RibbonOf("account"), "customizing.solution.componentMissing");
    }

    [TestMethod]
    public void MinimalZip_PartsAreUtf8WithoutByteOrderMarkOrDeclaration()
    {
        var zip = ExportedSolution.Read(Exported()).ForRibbon("acme_thing", RibbonDiff.Parse(RibbonDiffTests.Valid));

        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (var part in new[] { "solution.xml", "customizations.xml" })
        {
            using var content = new MemoryStream();
            using (var entry = archive.GetEntry(part)!.Open())
            {
                entry.CopyTo(content);
            }

            Assert.AreEqual((byte)'<', content.ToArray()[0], part);
            StringAssert.StartsWith(Encoding.UTF8.GetString(content.ToArray()), "<ImportExportXml", part);
        }
    }

    [TestMethod]
    public void ChoiceTarget_Name_IsTheTableWithoutColumn() =>
        Assert.AreEqual("acme_thing", new ChoiceTarget("acme_thing", null, null).Name);

    [TestMethod]
    public void PublicMembers_RejectNull()
    {
        var solution = ExportedSolution.Read(Exported());

        Assert.ThrowsExactly<ArgumentNullException>(() => ExportedSolution.Read(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => solution.ForRibbon("acme_thing", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => solution.ForExternalValues(null!, new Dictionary<int, string>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => solution.ForExternalValues(new ChoiceTarget(null, null, "acme_color"), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MergedRibbon.Read(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RibbonDiff.Parse(null!));
        var ribbon = RibbonDiff.Parse(RibbonDiffTests.Valid);
        Assert.ThrowsExactly<ArgumentNullException>(() => ribbon.CheckReferences(null!, new HashSet<string>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => ribbon.CheckReferences(new HashSet<string>(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryRibbon.PathOf(".", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryRibbon.Write(".", "acme_thing", null!));
    }

    [TestMethod]
    public void Keys_AllHaveEnglishText_AndNoTextIsUnused()
    {
        var keys = typeof(CustomizingErrorKeys).GetFields().Select(field => ((TranslationKey)field.GetValue(null)!).Value).Order(StringComparer.Ordinal).ToArray();
        using var stream = typeof(CustomizingErrorKeys).Assembly.GetManifestResourceStream("D365Tools.Solutions.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);
        var texts = new List<string>();
        Flatten(document.RootElement, string.Empty, texts);

        CollectionAssert.AreEqual(keys, texts.Order(StringComparer.Ordinal).ToArray());
    }

    private static void Flatten(JsonElement element, string prefix, List<string> keys)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(element.GetString()), prefix);
            keys.Add(prefix);
            return;
        }

        foreach (var property in element.EnumerateObject())
        {
            Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name, keys);
        }
    }
}
