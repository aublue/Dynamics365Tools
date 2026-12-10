// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Cli.Tests;

/// <summary>The <c>new</c> commands against a copy of the project template on disk; the scaffold content is tested in the scaffolding tests.</summary>
[TestClass]
public sealed class NewCommandTests
{
    private sealed class FixedDirectory(string path) : IWorkingDirectory
    {
        public string Path { get; } = path;
    }

    private static string TemplateDirectory()
    {
        for (var directory = AppContext.BaseDirectory; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            var candidate = Path.Combine(directory, "templates", "dataverse-project");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("template not found");
    }

    /// <summary>Copies the configuration, snapshot, i18n files, projects and form folders of the template.</summary>
    private static string CopyTemplate(CliHarness harness)
    {
        var root = Path.Combine(harness.Directory, "project");
        foreach (var path in Directory.EnumerateFiles(TemplateDirectory(), "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(TemplateDirectory(), path);
            var skipped = relative.Split(Path.DirectorySeparatorChar)[0] is "node_modules" || relative.Contains("node_modules", StringComparison.Ordinal)
                || relative.Contains(Path.Combine("bin", "Debug"), StringComparison.Ordinal) || relative.Contains("obj", StringComparison.Ordinal)
                || relative.EndsWith(".snk", StringComparison.Ordinal);
            if (!skipped)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, relative))!);
                File.Copy(path, Path.Combine(root, relative));
            }
        }

        return root;
    }

    [TestMethod]
    public async Task Plugin_WritesTheFilesAndReportsThem()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "plugin", "AccountAudit", "--table", "account", "--message", "Create", "--root", root);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "Created backend/Plugins/AccountAuditPlugin.cs\nCreated backend/Plugins.Tests/AccountAuditPluginTests.cs\n",
            harness.Out.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        StringAssert.Contains(File.ReadAllText(Path.Combine(root, "backend", "Plugins", "AccountAuditPlugin.cs")), "PluginStage.PreOperation", StringComparison.Ordinal);
        Assert.AreEqual(string.Empty, harness.Error.ToString());
    }

    [TestMethod]
    public async Task Plugin_WithAllOptions_PassesThem()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "plugin", "Thing", "--table", "account", "--message", "Update", "--stage", "PostOperation", "--mode", "Asynchronous", "--root", root);

        Assert.AreEqual(0, exitCode);
        var text = File.ReadAllText(Path.Combine(root, "backend", "Plugins", "ThingPlugin.cs"));
        StringAssert.Contains(text, "PluginMessage.Update", StringComparison.Ordinal);
        StringAssert.Contains(text, "PluginMode.Asynchronous", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task DryRun_PrintsThePlanAndWritesNothing()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "form-script", "account", "AccountMainForm", "Foo", "--dry-run", "--root", root);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "Would create frontend/forms/account/Foo.script.ts\nWould create frontend/test/foo.test.ts\nWould edit frontend/forms/account/AccountMainForm.entry.ts\n",
            harness.Out.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.IsFalse(File.Exists(Path.Combine(root, "frontend", "forms", "account", "Foo.script.ts")));
    }

    [TestMethod]
    public async Task FormScript_Run_EditsTheEntry()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "form-script", "account", "AccountMainForm", "Foo", "--root", root);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(harness.Out.ToString(), "Edited frontend/forms/account/AccountMainForm.entry.ts", StringComparison.Ordinal);
        StringAssert.Contains(File.ReadAllText(Path.Combine(root, "frontend", "forms", "account", "AccountMainForm.entry.ts")), "    FooScript,\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Json_WritesTheOperations()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "pcf", "Acme", "Greeter", "--dry-run", "--json", "--root", root);

        Assert.AreEqual(0, exitCode);
        var line = harness.Out.ToString().Trim();
        StringAssert.StartsWith(line, "{\"dryRun\":true,\"operations\":[{\"action\":\"create\",\"path\":\"pcf/Greeter/ControlManifest.Input.xml\"}", StringComparison.Ordinal);
        Assert.IsFalse(line.Contains('\n', StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task I18nKey_EditsEveryLanguageFile()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "i18n-key", "account.number.hint", "--en", "Hint {name}", "--de", "Hinweis {name}", "--root", root);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("Edited i18n/en.json\nEdited i18n/de.json\n", harness.Out.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        StringAssert.Contains(File.ReadAllText(Path.Combine(root, "i18n", "de.json")), "\"hint\": \"Hinweis {name}\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task I18nKey_WithoutAGermanText_FailsWithTheKey()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "i18n-key", "account.number.hint", "--en", "Hint", "--root", root);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("error scaffold.i18n.textMissing: Give a text for the language de.\n", harness.Error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task CustomApi_ExistingPlugin_IsNeverOverwritten()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "custom-api", "acme_CalculateScore", "--display-name", "D", "--description", "T", "--root", root);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "scaffold.file.exists", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task CustomApi_Run_WritesThePluginAfterTheReferenceIsRemoved()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);
        File.Delete(Path.Combine(root, "backend", "Plugins", "CalculateScorePlugin.cs"));
        File.Delete(Path.Combine(root, "backend", "Plugins.Tests", "CalculateScorePluginTests.cs"));

        var exitCode = await harness.RunAsync("new", "custom-api", "acme_CalculateScore", "--root", root);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(harness.Out.ToString(), "Created backend/Plugins/CalculateScorePlugin.cs", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task InvalidName_IsAUsageError()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);

        var exitCode = await harness.RunAsync("new", "pcf", "Acme", "greeter", "--root", root);

        Assert.AreEqual(2, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error scaffold.name.notPascalCase: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task WithoutRoot_TheProjectIsFoundFromTheWorkingDirectory()
    {
        using var harness = new CliHarness();
        var root = CopyTemplate(harness);
        var nested = Path.Combine(root, "backend", "Plugins");

        var exitCode = await harness.RunAsync(services => services.AddSingleton<IWorkingDirectory>(new FixedDirectory(nested)), "new", "pcf", "Acme", "Greeter");

        Assert.AreEqual(0, exitCode);
        Assert.IsTrue(File.Exists(Path.Combine(root, "pcf", "Greeter", "index.ts")));
    }

    [TestMethod]
    public async Task WithoutAProject_FailsWithTheKey()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(services => services.AddSingleton<IWorkingDirectory>(new FixedDirectory(harness.Directory)), "new", "pcf", "Acme", "Greeter");

        Assert.AreEqual(1, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error scaffold.root.notFound: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ProcessWorkingDirectory_IsTheCurrentDirectory()
    {
        Assert.AreEqual(Directory.GetCurrentDirectory(), new ProcessWorkingDirectory().Path);
    }
}
