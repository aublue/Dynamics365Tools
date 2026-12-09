// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class GenCommandTests
{
    private readonly IGeneratorRunner _generators = Substitute.For<IGeneratorRunner>();

    private void Configure(IServiceCollection services) => services.AddSingleton(_generators);

    private static string Join(IReadOnlyList<string> args) => string.Join('|', args);

    [TestMethod]
    public async Task Gen_WithoutOptions_DelegatesWithNoArguments_AndWritesToStandardOutput()
    {
        using var harness = new CliHarness();
        _generators.Run(Arg.Any<IReadOnlyList<string>>(), Arg.Any<TextWriter>()).Returns(call =>
        {
            call.Arg<TextWriter>().WriteLine("report line");
            return 0;
        });

        var exitCode = await harness.RunAsync(Configure, "gen");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("report line", harness.Out.ToString().TrimEnd());
        _generators.Received(1).Run(Arg.Is<IReadOnlyList<string>>(args => args.Count == 0), harness.Out);
    }

    [TestMethod]
    public async Task Gen_AllOptions_AreForwardedInOrder()
    {
        using var harness = new CliHarness();
        _generators.Run(Arg.Any<IReadOnlyList<string>>(), Arg.Any<TextWriter>()).Returns(1);

        var exitCode = await harness.RunAsync(Configure, "gen", "--check", "--root", "/repo", "--config", "a.json", "--config", "b.json");

        Assert.AreEqual(1, exitCode);
        _generators.Received(1).Run(
            Arg.Is<IReadOnlyList<string>>(args => Join(args) == "--check|--root|/repo|--config|a.json|--config|b.json"),
            Arg.Any<TextWriter>());
    }

    [TestMethod]
    public async Task Gen_Json_WrapsTheReportLines()
    {
        using var harness = new CliHarness();
        _generators.Run(Arg.Any<IReadOnlyList<string>>(), Arg.Any<TextWriter>()).Returns(call =>
        {
            call.Arg<TextWriter>().WriteLine("a: 1 file(s) differ");
            call.Arg<TextWriter>().WriteLine("  changed x.cs");
            return 1;
        });

        var exitCode = await harness.RunAsync(Configure, "gen", "--check", "--json");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("{\"exitCode\":1,\"output\":[\"a: 1 file(s) differ\",\"  changed x.cs\"]}", harness.Out.ToString().TrimEnd());
        _generators.Received(1).Run(Arg.Is<IReadOnlyList<string>>(args => Join(args) == "--check"), Arg.Is<TextWriter>(writer => writer != harness.Out));
    }

    [TestMethod]
    public async Task Gen_RealGenerators_NothingConfigured()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("gen", "--root", harness.Directory);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "Nothing configured: no d365tools.config.json in " + harness.Directory + ".",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Gen_RealGenerators_MissingConfigFile_FailsWithExitCode1()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("gen", "--check", "--root", harness.Directory, "--config", "missing.json");

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(harness.Out.ToString(), "missing.json", StringComparison.Ordinal);
    }
}
