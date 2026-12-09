// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Generators.Hosting;

namespace D365Tools.Cli;

/// <summary>Runs the code generators.</summary>
internal interface IGeneratorRunner
{
    /// <summary>Runs the generators.</summary>
    /// <param name="args">The generator arguments (<c>--check</c>, <c>--root</c>, <c>--config</c>).</param>
    /// <param name="output">Receives the report.</param>
    /// <returns>The exit code of the generators.</returns>
    int Run(IReadOnlyList<string> args, TextWriter output);
}

/// <summary>Runs <see cref="GeneratorHost"/> in the current directory.</summary>
internal sealed class GeneratorRunner : IGeneratorRunner
{
    /// <inheritdoc/>
    public int Run(IReadOnlyList<string> args, TextWriter output) =>
        GeneratorHost.CreateDefault(output).Run(args, Directory.GetCurrentDirectory());
}

/// <summary>The <c>gen</c> command: delegates to the generators.</summary>
internal sealed class GenCommand
{
    private readonly IGeneratorRunner _generators;
    private readonly CommandRunner _runner;

    private readonly Option<bool> _check = new("--check") { Description = "Compare instead of writing; exit code 1 when generated files differ." };
    private readonly Option<string?> _root = new("--root") { Description = "Directory with d365tools.config.json (default: current directory)." };
    private readonly Option<string[]> _config = new("--config") { Description = "Configuration file to run, relative to the root; repeatable." };

    /// <summary>Creates the command.</summary>
    /// <param name="generators">Runs the generators.</param>
    /// <param name="runner">Binds the handler.</param>
    public GenCommand(IGeneratorRunner generators, CommandRunner runner)
    {
        _generators = generators;
        _runner = runner;
    }

    /// <summary>Creates the <c>gen</c> command.</summary>
    /// <returns>The command.</returns>
    public Command Create()
    {
        var command = new Command("gen", "Run the code generators.") { _check, _root, _config };
        _runner.Bind(command, Run);
        return command;
    }

    private Task<int> Run(CommandContext context)
    {
        var args = new List<string>();
        if (context.Result.GetValue(_check))
        {
            args.Add("--check");
        }

        if (context.Result.GetValue(_root) is { } root)
        {
            args.AddRange(["--root", root]);
        }

        args.AddRange(context.Result.GetValue(_config)!.SelectMany(config => new[] { "--config", config }));
        return Task.FromResult(context.Output.Json ? RunJson(args, context.Output) : _generators.Run(args, context.Output.Out));
    }

    private int RunJson(List<string> args, CliOutput output)
    {
        using var report = new StringWriter();
        var code = _generators.Run(args, report);
        var lines = report.ToString().Split('\n', System.StringSplitOptions.RemoveEmptyEntries);
        output.Result(new GenDocument(code, lines));
        return code;
    }
}

/// <summary>Result of <c>gen --json</c>.</summary>
/// <param name="ExitCode">The exit code of the generators.</param>
/// <param name="Output">The report lines.</param>
internal sealed record GenDocument(int ExitCode, string[] Output);
