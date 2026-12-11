// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class RibbonDiffTests
{
    internal const string Valid =
        """
        <RibbonDiffXml>
          <CustomActions>
            <CustomAction Id="acme.hello.CustomAction" Location="Mscrm.Form.acme_thing.MainTab.Save.Controls._children" Sequence="10">
              <CommandUIDefinition>
                <Button Id="acme.hello.Button" Command="acme.hello.Command" LabelText="$LocLabels:acme.hello.Label" Image16by16="$webresource:acme_/icon.svg" />
                <Button Id="acme.other.Button" Command="Mscrm.SavePrimary" />
              </CommandUIDefinition>
            </CustomAction>
            <HideCustomAction HideActionId="acme.hide.Delete" Location="Mscrm.Form.acme_thing.Delete" />
          </CustomActions>
          <Templates><RibbonTemplates Id="Mscrm.Templates" /></Templates>
          <CommandDefinitions>
            <CommandDefinition Id="acme.hello.Command">
              <EnableRules><EnableRule Id="acme.hello.Enable" /><EnableRule Id="Mscrm.Enabled" /></EnableRules>
              <DisplayRules><DisplayRule Id="acme.hello.Display" /></DisplayRules>
              <Actions><JavaScriptFunction FunctionName="hello" Library="$webresource:acme_/hello.js" /></Actions>
            </CommandDefinition>
          </CommandDefinitions>
          <RuleDefinitions>
            <TabDisplayRules />
            <DisplayRules><DisplayRule Id="acme.hello.Display"><FormStateRule State="Existing" /></DisplayRule></DisplayRules>
            <EnableRules><EnableRule Id="acme.hello.Enable"><CustomRule FunctionName="ok" Library="$webresource:acme_/hello.js" /></EnableRule></EnableRules>
          </RuleDefinitions>
          <LocLabels>
            <LocLabel Id="acme.hello.Label"><Titles><Title description="Hello" languagecode="1033" /></Titles></LocLabel>
          </LocLabels>
        </RibbonDiffXml>
        """;

    private static readonly HashSet<string> NoIds = [];

    [TestMethod]
    public void Parse_Valid_ExposesDefinitionsReferencesAndSummary()
    {
        var ribbon = RibbonDiff.Parse(Valid);

        CollectionAssert.AreEqual(new[] { "acme.hello.Command" }, ribbon.DefinedCommands.ToArray());
        CollectionAssert.AreEqual(new[] { "acme.hello.Display", "acme.hello.Enable" }, ribbon.DefinedRules.ToArray());
        CollectionAssert.AreEqual(new[] { "Mscrm.SavePrimary", "acme.hello.Command" }, ribbon.ReferencedCommands.ToArray());
        CollectionAssert.AreEqual(new[] { "Mscrm.Enabled", "acme.hello.Display", "acme.hello.Enable" }, ribbon.ReferencedRules.ToArray());
        CollectionAssert.AreEqual(new[] { "acme_/hello.js", "acme_/icon.svg" }, ribbon.WebResources.ToArray());
        var summary = ribbon.Summary;
        Assert.AreEqual((1, 1, 2, 1), (summary.CustomActions, summary.HideCustomActions, summary.Rules, summary.Labels));
        CollectionAssert.AreEqual(new[] { "acme.hello.Command" }, summary.Commands.ToArray());
        StringAssert.StartsWith(ribbon.ToXml(), "<RibbonDiffXml>");
    }

    [TestMethod]
    public void CheckReferences_KnownFromMergedRibbon_Passes()
    {
        var ribbon = RibbonDiff.Parse(Valid);

        ribbon.CheckReferences(new HashSet<string> { "Mscrm.SavePrimary" }, new HashSet<string> { "Mscrm.Enabled" });
    }

    [TestMethod]
    public void CheckReferences_UnknownCommand_Fails()
    {
        var error = Expect.Error(() => RibbonDiff.Parse(Valid).CheckReferences(NoIds, new HashSet<string> { "Mscrm.Enabled" }), "customizing.ribbon.commandUnknown");

        Assert.AreEqual("Mscrm.SavePrimary", Expect.Argument(error, "command"));
    }

    [TestMethod]
    public void CheckReferences_UnknownRule_Fails()
    {
        var error = Expect.Error(() => RibbonDiff.Parse(Valid).CheckReferences(new HashSet<string> { "Mscrm.SavePrimary" }, NoIds), "customizing.ribbon.ruleUnknown");

        Assert.AreEqual("Mscrm.Enabled", Expect.Argument(error, "rule"));
    }

    [TestMethod]
    public void Parse_NotWellFormed_Fails() =>
        Expect.Error(() => RibbonDiff.Parse("<RibbonDiffXml>"), "customizing.ribbon.xmlInvalid");

    [TestMethod]
    public void Parse_Dtd_IsRejected() =>
        Expect.Error(() => RibbonDiff.Parse("<!DOCTYPE x [<!ENTITY a \"b\">]><RibbonDiffXml>&a;</RibbonDiffXml>"), "customizing.ribbon.xmlInvalid");

    [TestMethod]
    public void Parse_OtherRoot_Fails()
    {
        var error = Expect.Error(() => RibbonDiff.Parse("<Ribbon />"), "customizing.ribbon.rootInvalid");

        Assert.AreEqual("Ribbon", Expect.Argument(error, "element"));
    }

    [TestMethod]
    [DataRow("CustomActions")]
    [DataRow("Templates")]
    [DataRow("CommandDefinitions")]
    [DataRow("RuleDefinitions")]
    [DataRow("LocLabels")]
    public void Parse_MissingSection_Fails(string section)
    {
        var sections = new[] { "CustomActions", "Templates", "CommandDefinitions", "LocLabels" }.Where(name => name != section).Select(name => "<" + name + " />");
        var rules = section == "RuleDefinitions" ? string.Empty : "<RuleDefinitions />";

        var error = Expect.Error(() => RibbonDiff.Parse("<RibbonDiffXml>" + string.Concat(sections) + rules + "</RibbonDiffXml>"), "customizing.ribbon.elementMissing");

        Assert.AreEqual(section, Expect.Argument(error, "element"));
    }

    [TestMethod]
    [DataRow("acme.other.Button", "acme.hello.Button", "acme.hello.Button")]
    [DataRow("<CommandDefinitions>", "<CommandDefinitions><CommandDefinition Id=\"acme.hello.Command\" />", "acme.hello.Command")]
    [DataRow("HideActionId=\"acme.hide.Delete\"", "HideActionId=\"acme.hello.CustomAction\"", "acme.hello.CustomAction")]
    [DataRow("<TabDisplayRules />", "<TabDisplayRules><TabDisplayRule Id=\"acme.hello.Label\" /></TabDisplayRules>", "acme.hello.Label")]
    public void Parse_DuplicateDefinition_Fails(string from, string to, string id)
    {
        var xml = Valid.Replace(from, to, System.StringComparison.Ordinal);

        var error = Expect.Error(() => RibbonDiff.Parse(xml), "customizing.ribbon.duplicateId");

        Assert.AreEqual(id, Expect.Argument(error, "id"));
    }

    [TestMethod]
    public void Parse_RuleReferencesInsideCommands_AreNotDefinitions()
    {
        var xml = Valid.Replace("<EnableRule Id=\"Mscrm.Enabled\" />", "<EnableRule Id=\"Mscrm.Enabled\" /><EnableRule Id=\"acme.hello.Enable\" />", System.StringComparison.Ordinal);

        Assert.AreEqual(2, RibbonDiff.Parse(xml).ReferencedRules.Count(rule => rule.StartsWith("acme", System.StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Parse_UndefinedLabel_Fails()
    {
        var error = Expect.Error(() => RibbonDiff.Parse(Valid.Replace("<LocLabel Id=\"acme.hello.Label\">", "<LocLabel Id=\"other\">", System.StringComparison.Ordinal)), "customizing.ribbon.labelUnknown");

        Assert.AreEqual("acme.hello.Label", Expect.Argument(error, "label"));
    }

    [TestMethod]
    public void Parse_EmptyIds_AreIgnored()
    {
        var ribbon = RibbonDiff.Parse(Valid.Replace("Command=\"Mscrm.SavePrimary\"", "Command=\"\"", System.StringComparison.Ordinal));

        CollectionAssert.AreEqual(new[] { "acme.hello.Command" }, ribbon.ReferencedCommands.ToArray());
    }

    [TestMethod]
    public void MergedRibbon_ReadsCommandAndRuleIds()
    {
        var merged = MergedRibbon.Read(Zip("RibbonXml.xml", Valid));

        CollectionAssert.AreEqual(new[] { "acme.hello.Command" }, merged.Commands.ToArray());
        CollectionAssert.AreEqual(new[] { "acme.hello.Display", "acme.hello.Enable" }, merged.Rules.ToArray());
    }

    [TestMethod]
    public void MergedRibbon_EmptyZip_Fails() =>
        Expect.Error(() => MergedRibbon.Read(EmptyZip()), "customizing.solution.zipInvalid");

    [TestMethod]
    public void MergedRibbon_NotAZip_Fails()
    {
        var error = Expect.Error(() => MergedRibbon.Read([1, 2, 3]), "customizing.solution.zipInvalid");

        Assert.AreEqual("RibbonXml", Expect.Argument(error, "part"));
    }

    internal static byte[] Zip(params string[] nameAndContent)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < nameAndContent.Length; index += 2)
            {
                using var entry = archive.CreateEntry(nameAndContent[index]).Open();
                entry.Write(Encoding.UTF8.GetBytes(nameAndContent[index + 1]));
            }
        }

        return stream.ToArray();
    }

    private static byte[] EmptyZip() => Zip();
}
