// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.IO;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Hosting;

/// <summary>
/// Runs the generators for a command line; the entry point that command-line tools call. Without
/// <c>--config</c> it runs <c>d365tools.config.json</c> of the root directory and reports "nothing configured"
/// when there is none. Exit codes: 0 success, 1 diagnostics or (with <c>--check</c>) differing files, 2 usage
/// errors.
/// </summary>
public sealed class GeneratorHost
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code for diagnostics or differing files.</summary>
    public const int Failure = 1;

    /// <summary>Exit code for invalid arguments.</summary>
    public const int UsageError = 2;

    private readonly IFileSystem _fileSystem;
    private readonly TextWriter _output;

    /// <summary>Creates the host.</summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="output">Receives the report.</param>
    public GeneratorHost(IFileSystem fileSystem, TextWriter output)
    {
        _fileSystem = fileSystem;
        _output = output;
    }

    /// <summary>Creates a host on the real file system.</summary>
    /// <param name="output">Receives the report.</param>
    /// <returns>The host.</returns>
    public static GeneratorHost CreateDefault(TextWriter output) => new(new PhysicalFileSystem(), output);

    /// <summary>Runs the command line.</summary>
    /// <param name="args">The arguments, see <see cref="GeneratorArguments.Usage"/>.</param>
    /// <param name="workingDirectory">The directory that relative arguments refer to.</param>
    /// <returns>The exit code.</returns>
    public int Run(IReadOnlyList<string> args, string workingDirectory)
    {
        var arguments = GeneratorArguments.Parse(args, out var error);
        if (arguments is null || arguments.Help)
        {
            Write(error);
            Write(GeneratorArguments.Usage);
            return arguments is null ? UsageError : Success;
        }

        var root = arguments.Root is null ? workingDirectory : RelativePath.Resolve(workingDirectory, arguments.Root);
        var configs = ConfigFiles(root, arguments.Configs);
        if (configs.Count == 0)
        {
            Write($"Nothing configured: no {GeneratorConfig.FileName} in {root}.");
            return Success;
        }

        var results = configs.Select(config => RunConfig(root, config, arguments.Check)).ToArray();
        return results.All(ok => ok) ? Success : Failure;
    }

    private List<string> ConfigFiles(string root, IReadOnlyList<string> configs)
    {
        if (configs.Count > 0)
        {
            return configs.Select(config => RelativePath.Resolve(root, config)).ToList();
        }

        var defaultConfig = Path.Combine(root, GeneratorConfig.FileName);
        return _fileSystem.FileExists(defaultConfig) ? [defaultConfig] : [];
    }

    private bool RunConfig(string root, string configPath, bool check)
    {
        var name = RelativePath.From(root, configPath);
        var diagnostics = new List<Diagnostic>();
        var output = new GeneratorPipeline(_fileSystem).Run(configPath, diagnostics);
        if (output is null)
        {
            Write($"{name}: {diagnostics.Count} error(s)");
            diagnostics.ForEach(diagnostic => Write("  " + diagnostic));
            return false;
        }

        var synchronizer = new OutputSynchronizer(_fileSystem);
        var changes = synchronizer.Plan(output.Root, output.Files, output.OwnedDirectories);
        if (changes.Count == 0)
        {
            Write($"{name}: {output.Files.Count} generated file(s) up to date.");
            return true;
        }

        Write(check
            ? $"{name}: {changes.Count} file(s) differ from the generated output; run \"npm run gen\"."
            : $"{name}: {changes.Count} file(s) changed, {output.Files.Count} generated file(s) in total.");
        foreach (var change in changes)
        {
            Write($"  {change.Kind.ToString().ToLowerInvariant()} {change.Path}");
        }

        if (!check)
        {
            synchronizer.Apply(output.Root, changes);
        }

        return !check;
    }

    private void Write(string? line)
    {
        if (line is not null)
        {
            _output.WriteLine(line);
        }
    }
}
