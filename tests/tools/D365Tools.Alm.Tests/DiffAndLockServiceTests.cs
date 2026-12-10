// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Diff;
using D365Tools.Alm.Export;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Push;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;
using static D365Tools.Alm.Tests.TestSupport.Registrations;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class EnvironmentDiffTests
{
    private const string Manifest = "\uFEFF<ImportExportXml><SolutionManifest><UniqueName>acme_dev</UniqueName></SolutionManifest></ImportExportXml>";

    private static void Repository(AlmHarness harness, string manifestText = Manifest)
    {
        harness.Dir.Write("repo/Other/Solution.xml", manifestText);
        harness.Dir.Write("dist/registration-summary.json", "{\"version\":1,\"forms\":[{\"webResourceName\":\"acme_/a.js\"}]}");
        harness.Dir.Write("dist/acme_/a.js", "built");
        harness.Service.ExecuteAsync(Arg.Any<ExportSolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ExportSolutionResponse { Results = new ParameterCollection { { "ExportSolutionFile", new byte[] { 1 } } } });
        harness.Packager.UnpackAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Directory.CreateDirectory(Path.Combine(call.ArgAt<string>(1), "Other"));
            File.WriteAllText(Path.Combine(call.ArgAt<string>(1), "Other", "Solution.xml"), Manifest);
            return Task.CompletedTask;
        });
    }

    private static Entity WebResource(string content) =>
        new("webresource", Guid.NewGuid()) { ["name"] = "acme_/a.js", ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(content)) };

    [TestMethod]
    public async Task Diff_EqualEverywhere_HasNoDifferences_AndWritesNothing()
    {
        using var harness = new AlmHarness();
        Repository(harness);
        harness.Service.Answer("webresource", WebResource("built"));
        harness.Service.Answer("pluginassembly", AssemblyRow());
        harness.Service.Answer("plugintype", TypeRow());
        harness.Service.Answer("sdkmessageprocessingstep", StepRow(CreateStep()), StepRow(UpdateStep()));
        harness.Service.Answer("sdkmessageprocessingstepimage", ImageRow(Image(), UpdateStepId));
        var manifest = Write(harness.Dir, Registrations.Manifest());
        var request = new EnvDiffRequest(harness.Dir.Combine("repo"), new BuildArtifacts([new PluginAssemblyInput(Registrations.AssemblyName, AssemblyPath)], harness.Dir.Combine("dist")), [manifest]);

        var result = await harness.Alm.DiffAsync(harness.Service, request, CancellationToken.None);

        Assert.AreEqual("acme_dev", result.SolutionName);
        Assert.IsFalse(result.HasDifferences);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Manifest), File.ReadAllBytes(harness.Dir.Combine("repo/Other/Solution.xml")));
        Assert.AreEqual(0, harness.Service.Executed<PublishXmlRequest>().Count);
        harness.Locks.DidNotReceive().Create(Arg.Any<Microsoft.PowerPlatform.Dataverse.Client.IOrganizationServiceAsync2>(), Arg.Any<string>());
        CollectionAssert.AreEqual(new[] { "acme_dev", "acme_dev" }, harness.Service.Executed<ExportSolutionRequest>().Select(export => export.SolutionName).ToArray());
    }

    [TestMethod]
    public async Task Diff_ReportsSolutionPluginAndWebResourceDifferences_WithoutBuildCheck()
    {
        using var harness = new AlmHarness();
        Repository(harness, Manifest + " ");
        harness.Dir.Write("src/newer.cs", "x");
        harness.Service.Answer("webresource", WebResource("old"));
        harness.Service.Answer("pluginassembly");
        var manifest = Write(harness.Dir, Registrations.Manifest());
        var request = new EnvDiffRequest(harness.Dir.Combine("repo"), new BuildArtifacts([], harness.Dir.Combine("dist")), [manifest]);

        var result = await harness.Alm.DiffAsync(harness.Service, request, CancellationToken.None);

        Assert.IsTrue(result.HasDifferences);
        CollectionAssert.AreEqual(new[] { "Other/Solution.xml" }, result.Solution.Changed.ToArray());
        Assert.AreEqual(5, result.Plugins.Count);
        CollectionAssert.AreEqual(new[] { "acme_/a.js" }, result.WebResources.ToArray());
        Assert.IsFalse(harness.Service.Queries("pluginassembly").Single().ColumnSet.Columns.Contains("content"));
    }

    [TestMethod]
    public async Task Diff_ComparesTheContentOfTheMatchingBuiltAssembly()
    {
        using var harness = new AlmHarness();
        Repository(harness);
        harness.Service.Answer("pluginassembly", AssemblyRow(content: [1]));
        harness.Service.Answer("plugintype", TypeRow());
        harness.Service.Answer("sdkmessageprocessingstep", StepRow(CreateStep()), StepRow(UpdateStep()));
        harness.Service.Answer("sdkmessageprocessingstepimage", ImageRow(Image(), UpdateStepId));
        var manifest = Write(harness.Dir, Registrations.Manifest());
        var artifacts = new BuildArtifacts([new PluginAssemblyInput("Other", harness.Dir.Combine("missing.dll")), new PluginAssemblyInput(Registrations.AssemblyName, AssemblyPath)], null);

        var result = await harness.Alm.DiffAsync(harness.Service, new EnvDiffRequest(harness.Dir.Combine("repo"), artifacts, [manifest]), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "update assembly D365Tools.Alm (10000000-0000-0000-0000-000000000000): content" }, Lines(result.Plugins));
    }

    [TestMethod]
    public async Task Diff_WithoutBuiltAssembly_DoesNotReadTheContent()
    {
        using var harness = new AlmHarness();
        Repository(harness);
        var assembly = AssemblyRow();
        assembly.Attributes.Remove("content");
        harness.Service.Answer("pluginassembly", assembly);
        harness.Service.Answer("plugintype", TypeRow());
        harness.Service.Answer("sdkmessageprocessingstep", StepRow(CreateStep()), StepRow(UpdateStep()));
        harness.Service.Answer("sdkmessageprocessingstepimage", ImageRow(Image(), UpdateStepId));
        var manifest = Write(harness.Dir, Registrations.Manifest());

        var result = await harness.Alm.DiffAsync(harness.Service, new EnvDiffRequest(harness.Dir.Combine("repo"), BuildArtifacts.None, [manifest]), CancellationToken.None);

        Assert.IsFalse(result.HasDifferences);
        CollectionAssert.AreEqual(new[] { "name", "version", "culture", "publickeytoken" }, harness.Service.Queries("pluginassembly").Single().ColumnSet.Columns);
    }

    [TestMethod]
    public void TemporaryFolder_IsAFreshFolderBelowTemp_DeletedOnDispose()
    {
        string path;
        using (var folder = new TemporaryFolder())
        {
            path = folder.Path;
            Assert.IsTrue(Directory.Exists(path));
            Assert.AreEqual(Path.Combine(path, "x"), folder.Combine("x"));
        }

        StringAssert.StartsWith(Path.GetFileName(path), "dvt-alm-");
        Assert.AreEqual("dvt-alm-".Length + 32, Path.GetFileName(path).Length);
        Assert.AreEqual(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(path));
        Assert.IsFalse(Directory.Exists(path));
    }

    [TestMethod]
    public async Task Diff_WithoutManifestsAndWebResources_ComparesTheSolutionOnly()
    {
        using var harness = new AlmHarness();
        Repository(harness);

        var result = await harness.Alm.DiffAsync(harness.Service, new EnvDiffRequest(harness.Dir.Combine("repo"), BuildArtifacts.None, []), CancellationToken.None);

        Assert.IsFalse(result.HasDifferences);
        Assert.AreEqual(0, harness.Service.Queries("webresource").Count);
    }

    [TestMethod]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    public void HasDifferences_ForAnyKind(bool solution, bool plugin, bool web)
    {
        var result = new EnvDiffResult(
            "s",
            new FolderDiff(solution ? ["f"] : [], [], []),
            plugin ? [new PlanItem(PlanAction.Create, "step", Guid.Empty, "s", [])] : [],
            web ? ["w"] : []);

        Assert.IsTrue(result.HasDifferences);
    }
}

[TestClass]
public sealed class LockServiceTests
{
    [TestMethod]
    public async Task Status_AndRelease_UseTheNamedVariable()
    {
        using var harness = new AlmHarness();
        await harness.Store.TryCreateAsync(new LockState("agent-b", harness.Clock.Now, harness.Clock.Now.AddMinutes(1)), CancellationToken.None);

        var status = await harness.Alm.LockStatusAsync(harness.Service, "dvt_Lock", CancellationToken.None);
        var released = await harness.Alm.ReleaseLockAsync(harness.Service, "dvt_Lock", "agent-b", CancellationToken.None);

        Assert.AreEqual("agent-b", status.Holder!.Owner);
        Assert.AreEqual("agent-b", released!.Owner);
        Assert.IsNull(harness.Holder());
        harness.Locks.Received(2).Create(harness.Service, "dvt_Lock");
    }
}

[TestClass]
public sealed class AlmErrorKeysTests
{
    [TestMethod]
    public void EnglishTexts_CoverEveryKey_WithoutUnusedTexts()
    {
        var keys = typeof(AlmErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => ((TranslationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        using var stream = typeof(AlmErrorKeys).Assembly.GetManifestResourceStream("D365Tools.Alm.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);
        var texts = Flatten(document.RootElement, string.Empty).Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(keys, texts);
    }

    private static IEnumerable<string> Flatten(JsonElement element, string prefix) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().SelectMany(property => Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name))
            : [prefix];
}
