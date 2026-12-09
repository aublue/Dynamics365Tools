// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Generators.Hosting;

/// <summary>The parsed command line of the generator.</summary>
public sealed record GeneratorArguments
{
    /// <summary>The usage text.</summary>
    public const string Usage =
        "Usage: gen [--check] [--root <directory>] [--config <file>]...\n" +
        "  --check          Compare instead of writing; exit code 1 when generated files differ.\n" +
        "  --root <dir>     Directory with d365tools.config.json (default: current directory).\n" +
        "  --config <file>  Configuration file to run; repeatable; relative to the root. Replaces the default.";

    /// <summary>Gets a value indicating whether to compare instead of writing.</summary>
    public bool Check { get; init; }

    /// <summary>Gets a value indicating whether the usage was requested.</summary>
    public bool Help { get; init; }

    /// <summary>Gets the root directory, if given.</summary>
    public string? Root { get; init; }

    /// <summary>Gets the configuration files given on the command line.</summary>
    public IReadOnlyList<string> Configs { get; init; } = [];

    /// <summary>Parses the command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="error">The problem when parsing fails.</param>
    /// <returns>The arguments, or <see langword="null"/> when they are invalid.</returns>
    public static GeneratorArguments? Parse(IReadOnlyList<string> args, out string? error)
    {
        var result = new GeneratorArguments();
        var configs = new List<string>();
        error = null;
        for (var index = 0; index < args.Count && error is null; index++)
        {
            var name = args[index];
            var value = index + 1 < args.Count ? args[index + 1] : null;
            (result, error, var consumed) = Apply(result, configs, name, value);
            index += consumed;
        }

        return error is null ? result with { Configs = configs } : null;
    }

    private static (GeneratorArguments Result, string? Error, int Consumed) Apply(
        GeneratorArguments result, List<string> configs, string name, string? value) => name switch
    {
        "--check" => (result with { Check = true }, null, 0),
        "--help" or "-h" => (result with { Help = true }, null, 0),
        "--root" or "--config" when value is null => (result, $"Option {name} needs a value.", 0),
        "--root" => (result with { Root = value }, null, 1),
        "--config" => (AddConfig(result, configs, value!), null, 1),
        _ => (result, $"Unknown argument \"{name}\".", 0),
    };

    private static GeneratorArguments AddConfig(GeneratorArguments result, List<string> configs, string value)
    {
        configs.Add(value);
        return result;
    }
}
