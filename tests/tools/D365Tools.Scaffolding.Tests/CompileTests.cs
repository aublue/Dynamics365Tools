// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

/// <summary>
/// The templates are derived from the reference implementations; these tests keep them honest. The scaffolded C# is
/// compiled against the assemblies the template's own tests use (plug-in runtime, early-bound model, test library),
/// and the scaffolded TypeScript is type-checked with the template's frontend configuration.
/// </summary>
[TestClass]
public sealed class CompileTests
{
    private static string[] CompileErrors(IEnumerable<string> sources)
    {
        var framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var frameworkNames = framework.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var template = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "template-tests"), "*.dll")
            .Where(path => !frameworkNames.Contains(Path.GetFileNameWithoutExtension(path)));
        var references = framework.Concat(template).Select(path => (MetadataReference)MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "ScaffoldedCode",
            sources.Select(source => CSharpSyntaxTree.ParseText(source)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString())];
    }

    [TestMethod]
    public void PluginScaffolds_CompileForEveryMessageStageAndMode()
    {
        var project = Repository.Project(Repository.Template());
        var sources = new List<string>();
        var index = 0;
        foreach (var message in PluginScaffolder.Messages)
        {
            foreach (var (stage, mode) in new[] { ("PreValidation", "Synchronous"), ("PreOperation", "Synchronous"), ("PostOperation", "Synchronous"), ("PostOperation", "Asynchronous") })
            {
                var plan = PluginScaffolder.Plan(new PluginRequest("Case" + index++, "account", message, stage, mode), project);
                sources.AddRange(plan.Operations.Select(operation => operation.Content));
            }
        }

        CollectionAssert.AreEqual(Array.Empty<string>(), CompileErrors(sources));
    }

    [TestMethod]
    public void CustomApiScaffold_Compiles()
    {
        var files = Repository.Template();
        files.Files.Remove("backend/Plugins/CalculateScorePlugin.cs");
        files.Files.Remove("backend/Plugins.Tests/CalculateScorePluginTests.cs");

        var plan = CustomApiScaffolder.Plan(new CustomApiRequest("acme_CalculateScore", "Calculate", "Text"), Repository.Project(files));

        // The reference class of the same name is part of the referenced assembly; the source type wins (CS0436, a warning).
        CollectionAssert.AreEqual(Array.Empty<string>(), CompileErrors(plan.Operations.Select(operation => operation.Content)));
    }

    [TestMethod]
    public void FormScriptScaffold_PassesTheTypeCheckOfTheTemplateFrontend()
    {
        var files = Repository.Template();
        var project = Repository.Project(files);
        FormScriptScaffolder.Plan(new FormScriptRequest("account", "AccountMainForm", "Foo"), project).Apply();
        FormScriptScaffolder.Plan(new FormScriptRequest("account", "AccountMainForm", "BarBaz"), project).Apply();

        TypeCheck(files, "frontend");
    }

    [TestMethod]
    public void PcfScaffold_PassesTheTypeCheckOfTheTemplatePcfProject()
    {
        var files = Repository.Template();
        PcfScaffolder.Plan(new PcfRequest("Contoso", "Greeter"), Repository.Project(files)).Apply();

        TypeCheck(files, "pcf");
    }

    private static void TypeCheck(MemoryFiles files, string folder)
    {
        var temp = Path.Combine(Repository.Root, "tests", "TestResults", "scaffold-ts-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var (path, content) in files.Files.Where(file => file.Key.StartsWith(folder + "/", StringComparison.Ordinal)))
            {
                var target = Path.Combine(temp, "templates", "dataverse-project", path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, content);
            }

            foreach (var shared in new[] { "tsconfig.base.json", "templates/dataverse-project/vitest.shared.ts" })
            {
                File.Copy(Path.Combine(Repository.Root, shared), Path.Combine(temp, shared));
            }

            var tsc = Path.Combine(Repository.Root, "node_modules", "typescript", "bin", "tsc");
            var configuration = Path.Combine(temp, "templates", "dataverse-project", folder, "tsconfig.json");
            var (exitCode, output) = Run("node", tsc, "-p", configuration, "--noEmit");

            Assert.AreEqual(0, exitCode, output);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static (int ExitCode, string Output) Run(string fileName, params string[] arguments)
    {
        var info = new ProcessStartInfo(fileName) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        Assert.IsTrue(process.WaitForExit(TimeSpan.FromMinutes(5)), "tsc did not finish");
        return (process.ExitCode, output.Result + error.Result);
    }
}
