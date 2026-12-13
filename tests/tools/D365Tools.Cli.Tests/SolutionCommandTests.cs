// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class SolutionCommandTests
{
    private const string Manifest = "<ImportExportXml><SolutionManifest><Version>1.2.3.4</Version></SolutionManifest></ImportExportXml>";

    private static string Write(CliHarness harness, string relative, string content)
    {
        var path = Path.Combine(harness.Directory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Lines(StringWriter writer) => writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

    [TestMethod]
    public async Task Normalize_Check_ListsFilesAndExitsWithOne()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/b.xml", "<a/>");
        Write(harness, "sol/a.xml", "<a/>");

        var exitCode = await harness.RunAsync("solution", "normalize", Path.Combine(harness.Directory, "sol"), "--check");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("would change a.xml\nwould change b.xml\n", Lines(harness.Out));
    }

    [TestMethod]
    public async Task Normalize_Check_CleanFolder_PrintsNothingAndSucceeds()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/a.xml", "﻿<a/>");
        File.WriteAllBytes(Path.Combine(harness.Directory, "sol/a.xml"), [0xEF, 0xBB, 0xBF, (byte)'<', (byte)'a', (byte)'/', (byte)'>']);

        var exitCode = await harness.RunAsync("solution", "normalize", Path.Combine(harness.Directory, "sol"), "--check");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task Normalize_Writes_PrintsNothing_AndSucceeds()
    {
        using var harness = new CliHarness();
        var file = Write(harness, "sol/a.xml", "<a/>\r\n");

        var exitCode = await harness.RunAsync("solution", "normalize", Path.Combine(harness.Directory, "sol"));

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'<', (byte)'a', (byte)'/', (byte)'>' }, File.ReadAllBytes(file));
    }

    [TestMethod]
    public async Task Normalize_Json_ReportsTheResult()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/a.xml", "<a/>");

        var exitCode = await harness.RunAsync("solution", "normalize", Path.Combine(harness.Directory, "sol"), "--check", "--json");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("{\"filesChecked\":1,\"changed\":[\"a.xml\"],\"checkOnly\":true}", harness.Out.ToString().Trim());
    }

    [TestMethod]
    public async Task Normalize_MissingFolder_FailsWithErrorKey()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("solution", "normalize", Path.Combine(harness.Directory, "none"));

        Assert.AreEqual(1, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error solution.folder.notFound: The solution folder ", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Version_Set_WritesTheVersion()
    {
        using var harness = new CliHarness();
        var file = Write(harness, "sol/Other/Solution.xml", Manifest);

        var exitCode = await harness.RunAsync("solution", "version", Path.Combine(harness.Directory, "sol"), "--set", "2.0.0.1", "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("{\"previous\":\"1.2.3.4\",\"version\":\"2.0.0.1\"}", harness.Out.ToString().Trim());
        StringAssert.Contains(File.ReadAllText(file), "<Version>2.0.0.1</Version>", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("major", "2.0.0.0")]
    [DataRow("minor", "1.3.0.0")]
    [DataRow("build", "1.2.4.0")]
    [DataRow("revision", "1.2.3.5")]
    public async Task Version_Bump_IncreasesThePart(string part, string expected)
    {
        using var harness = new CliHarness();
        var file = Write(harness, "sol/Other/Solution.xml", Manifest);

        var exitCode = await harness.RunAsync("solution", "version", Path.Combine(harness.Directory, "sol"), "--bump", part);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        StringAssert.Contains(File.ReadAllText(file), $"<Version>{expected}</Version>", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Version_NeitherOrBothOptions_IsAUsageError()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Other/Solution.xml", Manifest);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(2, await harness.RunAsync("solution", "version", folder));
        Assert.AreEqual(2, await harness.RunAsync("solution", "version", folder, "--set", "1.0.0.0", "--bump", "major"));
        StringAssert.Contains(harness.Error.ToString(), "error cli.usage.invalid: Invalid command line: exactly one of --set and --bump is required", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Version_UnknownBumpPartOrBadVersion_Fails()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Other/Solution.xml", Manifest);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(2, await harness.RunAsync("solution", "version", folder, "--bump", "patch"));
        Assert.AreEqual(1, await harness.RunAsync("solution", "version", folder, "--set", "1.0"));
        StringAssert.Contains(harness.Error.ToString(), "error solution.version.invalid", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Mapping_WritesTheFile_AndListsEntriesInJson()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/WebResources/spk_a.js.data.xml", "<a/>");
        Write(harness, "dist/spk_a.js", "x");
        Write(harness, "dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"spk_a.js\"}]}");
        var outFile = Path.Combine(harness.Directory, "out", "map.xml");

        var exitCode = await harness.RunAsync(
            "solution", "mapping", outFile, "--solution-folder", Path.Combine(harness.Directory, "sol"), "--webresources", Path.Combine(harness.Directory, "dist"), "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("{\"entries\":[{\"map\":\"WebResources/spk_a.js\",\"to\":\"../dist/spk_a.js\"}]}", harness.Out.ToString().Trim());
        StringAssert.Contains(File.ReadAllText(outFile), "<FileToFile map=\"WebResources/spk_a.js\" to=\"../dist/spk_a.js\" />", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Mapping_PluginAssemblyOption_IsParsed()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/PluginAssemblies/P-1/P.dll.data.xml", "<a/>");
        Write(harness, "bin/P.dll", "x");
        var outFile = Path.Combine(harness.Directory, "map.xml");

        var exitCode = await harness.RunAsync(
            "solution", "mapping", outFile, "--solution-folder", Path.Combine(harness.Directory, "sol"), "--plugin-assembly", "P=" + Path.Combine(harness.Directory, "bin", "P.dll"));

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(File.ReadAllText(outFile), "map=\"PluginAssemblies/P-1/P.dll\" to=\"../bin/P.dll\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Mapping_WithoutInputs_IsAUsageError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("solution", "mapping", Path.Combine(harness.Directory, "m.xml"), "--solution-folder", harness.Directory);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "Invalid command line: give at least one --plugin-assembly or --webresources", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Mapping_InvalidPluginOption_Fails()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("solution", "mapping", Path.Combine(harness.Directory, "m.xml"), "--solution-folder", harness.Directory, "--plugin-assembly", "nonsense");

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "error solution.mapping.pluginSpecInvalid", StringComparison.Ordinal);
    }

    private static string CreateZip(CliHarness harness, string name, string first, string second)
    {
        var path = Path.Combine(harness.Directory, name);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            archive.CreateEntry(first);
            archive.CreateEntry(second);
        }

        return path;
    }

    [TestMethod]
    public async Task NormalizeZip_Check_ReportsAndKeepsTheFile()
    {
        using var harness = new CliHarness();
        var zip = CreateZip(harness, "s.zip", "b", "a");
        var before = File.ReadAllBytes(zip);

        var exitCode = await harness.RunAsync("solution", "normalize-zip", zip, "--check");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("would change " + zip + "\n", Lines(harness.Out));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(zip));
    }

    [TestMethod]
    public async Task NormalizeZip_Rewrites_ThenCheckIsClean()
    {
        using var harness = new CliHarness();
        var zip = CreateZip(harness, "s.zip", "b", "a");

        Assert.AreEqual(0, await harness.RunAsync("solution", "normalize-zip", zip));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        Assert.AreEqual(0, await harness.RunAsync("solution", "normalize-zip", zip, "--check", "--json"));
        Assert.AreEqual("{\"changed\":false,\"checkOnly\":true}", harness.Out.ToString().Trim());
    }

    [TestMethod]
    public async Task NormalizeZip_MissingFile_Fails()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("solution", "normalize-zip", Path.Combine(harness.Directory, "none.zip"));

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "error solution.file.notFound", StringComparison.Ordinal);
    }

    private const string Ribbon =
        "<RibbonDiffXml><CustomActions><HideCustomAction HideActionId=\"acme.hide\" Location=\"Mscrm.Form.account.Delete\" /></CustomActions>"
        + "<Templates /><CommandDefinitions /><RuleDefinitions /><LocLabels /></RibbonDiffXml>";

    [TestMethod]
    public async Task Ribbon_ShowsTheTableRibbon_AsTextOrJson()
    {
        using var harness = new CliHarness();
        var path = Write(harness, "sol/Entities/Account/RibbonDiff.xml", Ribbon);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(0, await harness.RunAsync("solution", "ribbon", folder, "--table", "account"));
        StringAssert.StartsWith(harness.Out.ToString(), "<RibbonDiffXml>", StringComparison.Ordinal);
        harness.Out.GetStringBuilder().Clear();
        Assert.AreEqual(0, await harness.RunAsync("solution", "ribbon", folder, "--table", "account", "--json"));

        var json = System.Text.Json.JsonElement.Parse(harness.Out.ToString());
        Assert.AreEqual(path, json.GetProperty("path").GetString());
        Assert.AreEqual(1, json.GetProperty("summary").GetProperty("hideCustomActions").GetInt32());
        Assert.IsFalse(json.GetProperty("changed").GetBoolean());
    }

    [TestMethod]
    public async Task Ribbon_Set_ChecksThenWritesTheFile()
    {
        using var harness = new CliHarness();
        var path = Write(harness, "sol/Entities/account/RibbonDiff.xml", Ribbon);
        var file = Write(harness, "new.xml", Ribbon.Replace("<LocLabels />", "<LocLabels></LocLabels>", StringComparison.Ordinal));
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(1, await harness.RunAsync("solution", "ribbon", folder, "--table", "account", "--set", file, "--check"));
        Assert.AreEqual("would change " + path + "\n", Lines(harness.Out));
        Assert.AreEqual(Ribbon, File.ReadAllText(path));
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(0, await harness.RunAsync("solution", "ribbon", folder, "--table", "account", "--set", file));
        Assert.AreEqual("wrote " + path + "\n", Lines(harness.Out));
        StringAssert.Contains(File.ReadAllText(path), "acme.hide", StringComparison.Ordinal);
        Assert.AreNotEqual(Ribbon, File.ReadAllText(path));
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(0, await harness.RunAsync("solution", "ribbon", folder, "--table", "account", "--set", file, "--check"));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    [DataRow("missing.xml", "error solution.file.notFound")]
    [DataRow("bad.xml", "error customizing.ribbon.xmlInvalid")]
    [DataRow(null, "error customizing.repository.tableNotFound")]
    public async Task Ribbon_Failures_AreReported(string? file, string error)
    {
        using var harness = new CliHarness();
        Write(harness, "bad.xml", "<RibbonDiffXml>");
        Directory.CreateDirectory(Path.Combine(harness.Directory, "sol"));
        var args = file is null
            ? new[] { "solution", "ribbon", Path.Combine(harness.Directory, "sol"), "--table", "account" }
            : ["solution", "ribbon", Path.Combine(harness.Directory, "sol"), "--table", "account", "--set", Path.Combine(harness.Directory, file)];

        Assert.AreEqual(1, await harness.RunAsync(args));
        StringAssert.Contains(harness.Error.ToString(), error, StringComparison.Ordinal);
    }

    private const string ActiveView =
        """
        <savedqueries xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <savedquery>
            <isquickfindquery>0</isquickfindquery>
            <isdefault>1</isdefault>
            <savedqueryid>{2757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4}</savedqueryid>
            <layoutxml>
              <grid name="resultset" jump="acme_name" select="1" icon="1" preview="1">
                <row name="result" id="acme_thingid"><cell name="acme_name" width="300" /></row>
              </grid>
            </layoutxml>
            <querytype>0</querytype>
            <fetchxml>
              <fetch version="1.0" mapping="logical">
                <entity name="acme_thing"><attribute name="acme_thingid" /><attribute name="acme_name" /></entity>
              </fetch>
            </fetchxml>
            <LocalizedNames><LocalizedName description="Active things" languagecode="1033" /></LocalizedNames>
          </savedquery>
        </savedqueries>
        """;

    [TestMethod]
    public async Task View_ListsAndChecksTheViews_FailingOnAProblem()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Entities/acme_Thing/SavedQueries/{2757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4}.xml", ActiveView);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(0, await harness.RunAsync("solution", "view", folder, "--table", "acme_thing"));
        Assert.AreEqual("2757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4 public Active things\n", Lines(harness.Out));
        harness.Out.GetStringBuilder().Clear();

        Write(harness, "sol/Entities/acme_Thing/SavedQueries/{b}.xml", ActiveView.Replace("2757a6a2", "1757a6a2", StringComparison.Ordinal).Replace("width=\"300\"", "width=\"0\"", StringComparison.Ordinal));
        Assert.AreEqual(1, await harness.RunAsync("solution", "view", folder, "--table", "acme_thing", "--json"));
        var views = System.Text.Json.JsonElement.Parse(harness.Out.ToString()).GetProperty("views");
        Assert.AreEqual(2, views.GetArrayLength());
        Assert.IsFalse(views[0].TryGetProperty("problem", out _));
        Assert.AreEqual("The layout column acme_name needs a positive width in pixels.", views[1].GetProperty("problem").GetString());
        harness.Out.GetStringBuilder().Clear();

        Write(harness, "sol/Entities/acme_Thing/SavedQueries/{b}.xml", ActiveView.Replace("2757a6a2", "1757a6a2", StringComparison.Ordinal).Replace("width=\"300\"", "width=\"0\"", StringComparison.Ordinal)
            .Replace("<LocalizedNames><LocalizedName description=\"Active things\" languagecode=\"1033\" /></LocalizedNames>", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual(1, await harness.RunAsync("solution", "view", folder, "--table", "acme_thing"));
        Assert.AreEqual(
            "2757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4 public Active things\n1757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4 public  - The layout column acme_name needs a positive width in pixels.\n",
            Lines(harness.Out));
    }

    [TestMethod]
    public async Task View_ShowsOneViewByName_AsTextOrJson()
    {
        using var harness = new CliHarness();
        var path = Write(harness, "sol/Entities/acme_thing/SavedQueries/a.xml", ActiveView);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(0, await harness.RunAsync("solution", "view", folder, "--table", "acme_thing", "--view", "active things"));
        StringAssert.StartsWith(harness.Out.ToString(), "<fetch version=\"1.0\"", StringComparison.Ordinal);
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(0, await harness.RunAsync("solution", "view", folder, "--table", "acme_thing", "--view", "2757a6a2-6b2b-4ff5-914c-7c99e2f4b3b4", "--json"));
        var json = System.Text.Json.JsonElement.Parse(harness.Out.ToString());
        Assert.AreEqual(path, json.GetProperty("path").GetString());
        Assert.AreEqual("acme_thingid", json.GetProperty("layout").GetProperty("rowId").GetString());
        Assert.AreEqual(300, json.GetProperty("content").GetProperty("columns")[0].GetProperty("width").GetInt32());
        Assert.IsTrue(json.GetProperty("view").GetProperty("isDefault").GetBoolean());
    }

    [TestMethod]
    [DataRow("acme_thing", "nope", "error customizing.repository.viewNotFound")]
    [DataRow("acme_other", null, "error customizing.repository.viewsNotFound")]
    [DataRow("acme_thing", "Broken", "error customizing.view.tableMismatch")]
    public async Task View_Failures_AreReported(string table, string? view, string error)
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Entities/acme_thing/SavedQueries/a.xml", ActiveView.Replace("Active things", "Broken", StringComparison.Ordinal).Replace("<entity name=\"acme_thing\">", "<entity name=\"acme_other\">", StringComparison.Ordinal));
        string[] args = ["solution", "view", Path.Combine(harness.Directory, "sol"), "--table", table];

        Assert.AreEqual(1, await harness.RunAsync(view is null ? args : [.. args, "--view", view]));
        StringAssert.Contains(harness.Error.ToString(), error, StringComparison.Ordinal);
    }

    private const string MainForm =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <forms xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <systemform>
            <formid>{4f439e9b-4a28-4588-bcbf-4c6a853db90f}</formid>
            <IsCustomizable>1</IsCustomizable>
            <form>
              <tabs>
                <tab name="general" id="{0842433e-4048-4c77-ac3a-7e1230128c40}">
                  <labels><label description="General" languagecode="1033" /></labels>
                  <columns><column width="100%"><sections>
                    <section name="main" id="{f1e0405d-98d4-4e22-8468-e27f18b43116}" columns="2">
                      <labels><label description="Main" languagecode="1033" /></labels>
                      <rows>
                        <row><cell id="{a}"><control id="acme_name" classid="{4273EDBD-AC1D-40D3-9FB2-095C621B552D}" datafieldname="acme_name" /></cell><cell id="{b}"><control id="ownerid" classid="{270BD3DB-D9AF-4782-9025-509E298DEC0A}" datafieldname="ownerid" /></cell></row>
                      </rows>
                    </section>
                  </sections></column></columns>
                </tab>
              </tabs>
            </form>
            <LocalizedNames><LocalizedName description="Information" languagecode="1033" /></LocalizedNames>
          </systemform>
        </forms>
        """;

    [TestMethod]
    public async Task Form_ListsAndChecksTheForms_AndShowsOneAsAMap()
    {
        using var harness = new CliHarness();
        var path = Write(harness, "sol/Entities/acme_Thing/FormXml/main/{4f439e9b-4a28-4588-bcbf-4c6a853db90f}.xml", MainForm);
        var folder = Path.Combine(harness.Directory, "sol");

        Assert.AreEqual(0, await harness.RunAsync("solution", "form", folder, "--table", "acme_thing"));
        Assert.AreEqual("4f439e9b-4a28-4588-bcbf-4c6a853db90f main Information\n", Lines(harness.Out));
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(0, await harness.RunAsync("solution", "form", folder, "--table", "acme_thing", "--form", "information"));
        Assert.AreEqual(
            "Tab \"General\" (general) [100%]\n  Column 1 (100%)\n    Section \"Main\" (main), columns layout, 2 columns\n"
            + "    +------------------------+------------------------+\n    | acme_name              | ownerid                |\n    +------------------------+------------------------+\n",
            Lines(harness.Out));
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(0, await harness.RunAsync("solution", "form", folder, "--table", "acme_thing", "--form", "4f439e9b-4a28-4588-bcbf-4c6a853db90f", "--json"));
        var json = System.Text.Json.JsonElement.Parse(harness.Out.ToString());
        Assert.AreEqual(path, json.GetProperty("path").GetString());
        Assert.AreEqual("main", json.GetProperty("form").GetProperty("type").GetString());
        Assert.AreEqual(0, json.GetProperty("form").GetProperty("problems").GetArrayLength());
        StringAssert.StartsWith(json.GetProperty("map").GetString(), "Tab \"General\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Form_Problems_FailTheCheck()
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Entities/acme_thing/FormXml/main/a.xml", MainForm.Replace("id=\"ownerid\"", "id=\"acme_name\"", StringComparison.Ordinal));
        var folder = Path.Combine(harness.Directory, "sol");

        Write(harness, "sol/Entities/acme_thing/FormXml/main/b.xml", MainForm.Replace("4f439e9b", "5f439e9b", StringComparison.Ordinal)
            .Replace("<LocalizedNames><LocalizedName description=\"Information\" languagecode=\"1033\" /></LocalizedNames>", string.Empty, StringComparison.Ordinal));

        Assert.AreEqual(1, await harness.RunAsync("solution", "form", folder, "--table", "acme_thing"));
        StringAssert.Contains(Lines(harness.Out), "4f439e9b-4a28-4588-bcbf-4c6a853db90f main Information - The form uses the control id acme_name more than once.\n", StringComparison.Ordinal);
        StringAssert.Contains(Lines(harness.Out), "5f439e9b-4a28-4588-bcbf-4c6a853db90f main \n", StringComparison.Ordinal);
        harness.Out.GetStringBuilder().Clear();

        Assert.AreEqual(1, await harness.RunAsync("solution", "form", folder, "--table", "acme_thing", "--form", "Information"));
        StringAssert.EndsWith(Lines(harness.Out), "\nProblem: The form uses the control id acme_name more than once.\n", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("acme_thing", "nope", "error customizing.repository.formNotFound")]
    [DataRow("acme_other", null, "error customizing.repository.formsNotFound")]
    public async Task Form_Failures_AreReported(string table, string? form, string error)
    {
        using var harness = new CliHarness();
        Write(harness, "sol/Entities/acme_thing/FormXml/main/a.xml", MainForm);
        string[] args = ["solution", "form", Path.Combine(harness.Directory, "sol"), "--table", table];

        Assert.AreEqual(1, await harness.RunAsync(form is null ? args : [.. args, "--form", form]));
        StringAssert.Contains(harness.Error.ToString(), error, StringComparison.Ordinal);
    }
}
