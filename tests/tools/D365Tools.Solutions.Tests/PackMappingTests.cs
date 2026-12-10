// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class PackMappingTests
{
    private const string PluginDirectory = "PluginAssemblies/Contoso.Plugins-11111111-2222-3333-4444-555555555555";

    private sealed record Env(TempDirectory Temp, string Solution, string Dist, string Dll) : IDisposable
    {
        public void Dispose() => Temp.Dispose();
    }

    private static string Summary(params string[] names) =>
        "{\"version\":1,\"forms\":[" + string.Join(',', names.Select(name => $"{{\"webResourceName\":\"{name}\",\"functionName\":\"f\",\"scripts\":[],\"sizeBytes\":1}}")) + "]}";

    private static Env Setup()
    {
        var temp = new TempDirectory();
        var solution = temp.CopyFixture("variant-crlf/src", "repo/solution");
        var dist = temp.Combine("repo/frontend/dist");
        temp.WriteText("repo/frontend/dist/spk_/main.js", "main");
        temp.WriteText("repo/frontend/dist/spk_/lib.js", "lib");
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/main.js", "spk_/lib.js"));
        var dll = temp.WriteText("repo/plugins/bin/Contoso.Plugins.dll", "dll");
        return new Env(temp, solution, dist, dll);
    }

    [TestMethod]
    public void Build_PluginsFirst_ThenWebResources_EachOrderedByName_RelativeToTheSolutionFolder()
    {
        using var env = Setup();
        var (temp, solution, dist, dll) = env;

        var entries = PackMapping.Build(new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", dll)], dist));

        CollectionAssert.AreEqual(
            new[]
            {
                new MappingEntry(PluginDirectory + "/Contoso.Plugins.dll", "../plugins/bin/Contoso.Plugins.dll"),
                new MappingEntry("WebResources/spk_/lib.js", "../frontend/dist/spk_/lib.js"),
                new MappingEntry("WebResources/spk_/main.js", "../frontend/dist/spk_/main.js"),
            },
            entries.ToArray());
    }

    [TestMethod]
    public void Build_Output_DoesNotDependOnInputOrder()
    {
        using var env = Setup();
        var (temp, solution, dist, dll) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/main.js", "spk_/lib.js"));
        var first = PackMapping.Build(new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", dll)], dist));
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/lib.js", "spk_/main.js"));

        var second = PackMapping.Build(new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", dll)], dist));

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
    }

    [TestMethod]
    public void Build_SeveralPlugins_AreOrderedByNameOrdinal()
    {
        using var temp = new TempDirectory();
        temp.WriteText("s/PluginAssemblies/B-1/B.dll.data.xml", "<a/>");
        temp.WriteText("s/PluginAssemblies/a-2/a.dll", "x");
        temp.WriteText("b/B.dll", "x");
        temp.WriteText("b/a.dll", "x");

        var entries = PackMapping.Build(new MappingRequest(temp.Combine("s"), [new("a", temp.Combine("b/a.dll")), new("B", temp.Combine("b/B.dll"))], null));

        CollectionAssert.AreEqual(new[] { "PluginAssemblies/B-1/B.dll", "PluginAssemblies/a-2/a.dll" }, entries.Select(entry => entry.Map).ToArray());
    }

    [TestMethod]
    public void Build_PluginFoundByTheBinaryOrByItsDataFile()
    {
        using var temp = new TempDirectory();
        temp.WriteText("s/PluginAssemblies/One-1/One.dll", "x");
        temp.WriteText("s/PluginAssemblies/Two-2/Two.dll.data.xml", "<a/>");
        temp.WriteText("b/One.dll", "x");
        temp.WriteText("b/Two.dll", "x");

        var entries = PackMapping.Build(new MappingRequest(temp.Combine("s"), [new("One", temp.Combine("b/One.dll")), new("Two", temp.Combine("b/Two.dll"))], null));

        Assert.AreEqual(2, entries.Count);
    }

    [TestMethod]
    public void Build_PluginNotInSolution_Fails()
    {
        using var env = Setup();
        var (temp, solution, _, dll) = env;

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [new PluginAssemblyInput("Other", dll)], null)), "solution.mapping.pluginNotFound");

        Assert.AreEqual("Other", Expect.Argument(error, "name"));
    }

    [TestMethod]
    public void Build_SolutionWithoutPluginFolder_Fails()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("s"));

        Expect.Error(() => PackMapping.Build(new MappingRequest(temp.Combine("s"), [new PluginAssemblyInput("A", "x.dll")], null)), "solution.mapping.pluginNotFound");
    }

    [TestMethod]
    public void Build_PluginInTwoFolders_Fails()
    {
        using var temp = new TempDirectory();
        temp.WriteText("s/PluginAssemblies/A-1/A.dll", "x");
        temp.WriteText("s/PluginAssemblies/A-2/A.dll.data.xml", "<a/>");
        temp.WriteText("b/A.dll", "x");

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(temp.Combine("s"), [new PluginAssemblyInput("A", temp.Combine("b/A.dll"))], null)), "solution.mapping.pluginAmbiguous");

        Assert.AreEqual("A", Expect.Argument(error, "name"));
    }

    [TestMethod]
    public void Build_BuiltPluginMissing_Fails()
    {
        using var env = Setup();
        var (temp, solution, _, _) = env;
        var missing = temp.Combine("nope.dll");

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", missing)], null)), "solution.file.notFound");

        Assert.AreEqual(missing, Expect.Argument(error, "path"));
    }

    [TestMethod]
    public void Build_MissingSolutionFolder_Fails()
    {
        using var temp = new TempDirectory();

        Expect.Error(() => PackMapping.Build(new MappingRequest(temp.Combine("none"), [], null)), "solution.folder.notFound");
    }

    [TestMethod]
    public void Build_NothingToMap_GivesNoEntries()
    {
        using var temp = new TempDirectory();

        Assert.AreEqual(0, PackMapping.Build(new MappingRequest(temp.Path, [], null)).Count);
    }

    [TestMethod]
    public void Build_WebResourceWithoutSolutionEntry_Fails()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/new.js"));

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.mapping.webResourceNotInSolution");

        Assert.AreEqual("spk_/new.js", Expect.Argument(error, "name"));
    }

    [TestMethod]
    public void Build_WebResourcePresentAsBinaryInSolution_IsAccepted()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        File.Delete(Path.Combine(solution, "WebResources", "spk_", "main.js.data.xml"));
        temp.WriteText("repo/solution/WebResources/spk_/main.js", "old");

        var entries = PackMapping.Build(new MappingRequest(solution, [], dist));

        Assert.AreEqual(2, entries.Count);
    }

    [TestMethod]
    public void Build_BuiltWebResourceMissing_Fails()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        File.Delete(Path.Combine(dist, "spk_", "lib.js"));

        Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.file.notFound");
    }

    [TestMethod]
    public void Build_DuplicateWebResource_Fails()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/main.js", "spk_/main.js"));

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.mapping.duplicateWebResource");

        Assert.AreEqual("spk_/main.js", Expect.Argument(error, "name"));
    }

    [TestMethod]
    public void Build_MissingSummary_Fails()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        File.Delete(Path.Combine(dist, PackMapping.SummaryFileName));

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.mapping.summaryMissing");

        Assert.AreEqual(Path.Combine(dist, PackMapping.SummaryFileName), Expect.Argument(error, "path"));
    }

    [TestMethod]
    public void Build_SummaryAsPlainArray_IsInvalid()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, "[{\"webResourceName\":\"spk_/main.js\"}]");

        Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.mapping.summaryInvalid");
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("{\"version\":1}")]
    [DataRow("{\"version\":\"1\"}")]
    [DataRow("{\"version\":1,\"forms\":{}}")]
    [DataRow("{\"version\":1,\"forms\":[{}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":1}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":null}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":\"\"}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":\"/a\"}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":\"../a\"}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":\"x/../../a\"}]}")]
    [DataRow("{\"version\":1,\"forms\":[{\"webResourceName\":\"a\\\\b\"}]}")]
    public void Build_InvalidSummary_Fails(string json)
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, json);

        Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), "solution.mapping.summaryInvalid");
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("2")]
    [DataRow("1.5")]
    public void Build_OtherSummaryVersion_IsAKeyedError(string version)
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, "{\"version\":" + version + ",\"forms\":[]}");

        var error = Expect.Error(() => PackMapping.Build(new MappingRequest(solution, [], dist)), version == "1.5" ? "solution.mapping.summaryInvalid" : "solution.mapping.summaryVersionUnsupported");

        Assert.AreEqual(version == "1.5" ? null : version, Expect.Argument(error, "version"));
    }

    [TestMethod]
    public void Build_NamesThatMerelyContainDots_AreFine()
    {
        using var env = Setup();
        var (temp, solution, dist, _) = env;
        temp.WriteText("repo/solution/WebResources/spk_/a..b.js.data.xml", "<a/>");
        temp.WriteText("repo/frontend/dist/spk_/a..b.js", "x");
        temp.WriteText("repo/frontend/dist/" + PackMapping.SummaryFileName, Summary("spk_/a..b.js"));

        Assert.AreEqual(1, PackMapping.Build(new MappingRequest(solution, [], dist)).Count);
    }

    [TestMethod]
    public void Render_WritesOneDirectivePerLine_AndEscapes()
    {
        var text = PackMapping.Render([new MappingEntry("WebResources/a&b.js", "../x \"y\".js"), new MappingEntry("m2", "t2")]);

        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Mapping>\n  <FileToFile map=\"WebResources/a&amp;b.js\" to=\"../x &quot;y&quot;.js\" />\n  <FileToFile map=\"m2\" to=\"t2\" />\n</Mapping>\n",
            text);
    }

    [TestMethod]
    public void Render_Empty_IsAnEmptyMapping()
    {
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Mapping />\n", PackMapping.Render([]));
    }

    [TestMethod]
    public void Write_CreatesTheFolder_WithoutByteOrderMark_AndIsDeterministic()
    {
        using var env = Setup();
        var (temp, solution, dist, dll) = env;
        var request = new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", dll)], dist);
        var file = temp.Combine("out/deep/mapping.xml");

        var entries = PackMapping.Write(file, request);
        var first = File.ReadAllBytes(file);
        PackMapping.Write(file, request);

        Assert.AreEqual(3, entries.Count);
        Assert.AreEqual((byte)'<', first[0]);
        CollectionAssert.AreEqual(first, File.ReadAllBytes(file));
        Assert.IsFalse(File.ReadAllText(file).Contains('\r', StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_RelativeOutputFileInTheCurrentDirectory_Works()
    {
        using var env = Setup();
        var (temp, solution, _, dll) = env;
        var request = new MappingRequest(solution, [new PluginAssemblyInput("Contoso.Plugins", dll)], null);
        var name = "mapping-" + Guid.NewGuid().ToString("N") + ".xml";

        try
        {
            PackMapping.Write(name, request);

            Assert.IsTrue(File.Exists(name));
        }
        finally
        {
            File.Delete(name);
        }
    }

    [TestMethod]
    [DataRow("a=b", "a", "b")]
    [DataRow("a=b=c", "a", "b=c")]
    [DataRow("Contoso.Plugins=/x/y.dll", "Contoso.Plugins", "/x/y.dll")]
    public void PluginAssemblyInput_Parse(string value, string name, string path)
    {
        Assert.AreEqual(new PluginAssemblyInput(name, path), PluginAssemblyInput.Parse(value));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("=path")]
    [DataRow("name=")]
    public void PluginAssemblyInput_Parse_Invalid(string value)
    {
        var error = Expect.Error(() => PluginAssemblyInput.Parse(value), "solution.mapping.pluginSpecInvalid");

        Assert.AreEqual(value, Expect.Argument(error, "value"));
    }
}
