// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Generators.Hosting;
using D365Tools.Generators.IO;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Generators.Tests.Hosting;

[TestClass]
public sealed class GeneratorHostTests
{
    private const string I18n = "{ \"i18n\": { \"source\": \"i18n\", \"references\": [\"src/**\"], \"typescript\": { \"output\": \"out\" } } }";

    private static (int ExitCode, string Output) Run(IFileSystem fileSystem, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        var exitCode = new GeneratorHost(fileSystem, output).Run(args, InMemoryFileSystem.Root);
        return (exitCode, output.ToString());
    }

    private static InMemoryFileSystem Project(string directory) => new InMemoryFileSystem()
        .With(directory + "/d365tools.config.json", I18n)
        .With(directory + "/i18n/en.json", "{ \"app\": { \"title\": \"Title\" } }")
        .With(directory + "/i18n/de.json", "{ \"app\": { \"title\": \"Titel\" } }")
        .With(directory + "/src/form.ts", "app_title");

    [TestMethod]
    public void Run_NoConfiguration_ReportsNothingConfigured()
    {
        var (exitCode, output) = Run(new InMemoryFileSystem());

        Assert.AreEqual(GeneratorHost.Success, exitCode);
        Assert.AreEqual("Nothing configured: no d365tools.config.json in /work.\n", output);
    }

    [TestMethod]
    public void Run_RootOption_LooksForTheDefaultConfigThere()
    {
        var fileSystem = Project("sub");

        var (exitCode, output) = Run(fileSystem, "--root", "sub");

        Assert.AreEqual(GeneratorHost.Success, exitCode, output);
        Assert.AreEqual("d365tools.config.json: 1 file(s) changed, 1 generated file(s) in total.\n  create out/texts.ts\n", output);
        CollectionAssert.AreEqual(new[] { "sub/out/texts.ts" }, fileSystem.Written);
    }

    [TestMethod]
    public void Run_Check_NeverWrites()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.FileExists(Arg.Any<string>()).Returns(true);
        fileSystem.ReadAllText("/work/d365tools.config.json").Returns(I18n);
        fileSystem.ReadAllText("/work/i18n/en.json").Returns("{ \"public\": { \"x\": \"X\" } }");
        fileSystem.ReadAllText("/work/i18n/de.json").Returns("{ \"public\": { \"x\": \"Y\" } }");
        fileSystem.ReadAllText("/work/out/texts.ts").Returns("old");
        fileSystem.EnumerateFiles(Arg.Any<string>()).Returns([]);

        var (exitCode, output) = Run(fileSystem, "--check");

        Assert.AreEqual(GeneratorHost.Failure, exitCode);
        Assert.AreEqual(
            "d365tools.config.json: 1 file(s) differ from the generated output; run \"npm run gen\".\n  update out/texts.ts\n",
            output);
        fileSystem.DidNotReceiveWithAnyArgs().WriteAllText(default!, default!);
        fileSystem.DidNotReceiveWithAnyArgs().DeleteFile(default!);
    }

    [TestMethod]
    public void Run_SeveralConfigs_RunsAllAndFailsIfOneFails()
    {
        var fileSystem = Project("a").With("b/d365tools.config.json", "{}");

        var (exitCode, output) = Run(fileSystem, "--config", "missing.json", "--config", "a/d365tools.config.json", "--config", "b/d365tools.config.json");

        Assert.AreEqual(GeneratorHost.Failure, exitCode);
        Assert.AreEqual(
            "missing.json: 1 error(s)\n" +
            "  error generator.config.notFound: The configuration file /work/missing.json does not exist.\n" +
            "a/d365tools.config.json: 1 file(s) changed, 1 generated file(s) in total.\n" +
            "  create out/texts.ts\n" +
            "b/d365tools.config.json: 0 generated file(s) up to date.\n",
            output);
    }

    [TestMethod]
    public void Run_TwoModulesWritingTheSameFile_ReportsPathConflict()
    {
        var fileSystem = Project("a").With(
            "a/d365tools.config.json",
            "{ \"i18n\": { \"source\": \"i18n\", \"references\": [\"src/**\"], \"csharp\": { \"output\": \"cs\", \"namespace\": \"N\", \"keysClass\": \"Same\", \"catalogClass\": \"Same\" } } }")
            .With("a/src/form.cs", "App.Title");

        var (exitCode, output) = Run(fileSystem, "--config", "a/d365tools.config.json");

        Assert.AreEqual(GeneratorHost.Failure, exitCode);
        StringAssert.Contains(output, "cs/Same.g.cs: error generator.output.pathConflict: More than one generator module writes \"cs/Same.g.cs\".", StringComparison.Ordinal);
        Assert.IsEmpty(fileSystem.Written);
    }

    [TestMethod]
    public void Run_GeneratedFileInOutputRoot_DoesNotCountAsReference()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("d365tools.config.json", "{ \"i18n\": { \"source\": \"i18n\", \"references\": [\"*.ts\"], \"typescript\": { \"output\": \".\" } } }")
            .With("i18n/en.json", "{ \"app\": { \"title\": \"Title\" } }")
            .With("i18n/de.json", "{ \"app\": { \"title\": \"Titel\" } }")
            .With("texts.ts", D365Tools.Generators.Output.GeneratedHeader.Text + "export const app_title = 1;");

        var (exitCode, output) = Run(fileSystem);

        Assert.AreEqual(GeneratorHost.Failure, exitCode);
        StringAssert.Contains(output, "error generator.i18n.unusedKey", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_AllConfigsSucceed_ReturnsSuccess()
    {
        var (exitCode, _) = Run(Project("a").With("b/d365tools.config.json", "{}"), "--config", "a/d365tools.config.json", "--config", "b/d365tools.config.json");

        Assert.AreEqual(GeneratorHost.Success, exitCode);
    }

    [TestMethod]
    public void Run_Help_PrintsUsage()
    {
        var (exitCode, output) = Run(new InMemoryFileSystem(), "--help");

        Assert.AreEqual(GeneratorHost.Success, exitCode);
        Assert.AreEqual(GeneratorArguments.Usage + "\n", output);
    }

    [TestMethod]
    public void Run_InvalidArguments_PrintsErrorAndUsage()
    {
        var (exitCode, output) = Run(new InMemoryFileSystem(), "--bogus");

        Assert.AreEqual(GeneratorHost.UsageError, exitCode);
        Assert.AreEqual("Unknown argument \"--bogus\".\n" + GeneratorArguments.Usage + "\n", output);
    }

    [TestMethod]
    public void Program_Main_RunsInTheCurrentDirectory()
    {
        using var temp = new TempDirectory();
        var previousDirectory = Directory.GetCurrentDirectory();
        var previousOutput = Console.Out;
        using var output = new StringWriter();
        try
        {
            Directory.SetCurrentDirectory(temp.Path);
            Console.SetOut(output);

            var exitCode = Cli.Program.Main([]);

            Assert.AreEqual(GeneratorHost.Success, exitCode);
            StringAssert.StartsWith(output.ToString(), "Nothing configured: no d365tools.config.json in ", StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(previousOutput);
            Directory.SetCurrentDirectory(previousDirectory);
        }
    }
}
