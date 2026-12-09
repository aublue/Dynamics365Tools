// SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;

namespace D365Tools.Cli;

/// <summary>The values of the global options.</summary>
/// <param name="Json">Machine-readable output.</param>
/// <param name="Verbose">Diagnostics on standard error.</param>
/// <param name="NoColor">No colored output.</param>
internal sealed record OutputSettings(bool Json = false, bool Verbose = false, bool NoColor = false);

/// <summary>The global options, valid for every command.</summary>
internal sealed class GlobalOptions
{
    /// <summary>Gets the option that switches to machine-readable output.</summary>
    public Option<bool> Json { get; } = new("--json") { Description = "Write machine-readable JSON instead of text.", Recursive = true };

    /// <summary>Gets the option that enables diagnostics.</summary>
    public Option<bool> Verbose { get; } = new("--verbose") { Description = "Write diagnostics to standard error.", Recursive = true };

    /// <summary>Gets the option that disables colors.</summary>
    public Option<bool> NoColor { get; } = new("--no-color") { Description = "Do not use colors.", Recursive = true };

    /// <summary>Adds the options to a command.</summary>
    /// <param name="command">The root command.</param>
    public void AddTo(Command command)
    {
        command.Add(Json);
        command.Add(Verbose);
        command.Add(NoColor);
    }

    /// <summary>Reads the option values of a parse result.</summary>
    /// <param name="result">The parse result.</param>
    /// <returns>The settings.</returns>
    public OutputSettings Read(ParseResult result) =>
        new(result.GetValue(Json), result.GetValue(Verbose), result.GetValue(NoColor));
}

/// <summary>The settings of the current run; logging reads them while the run is in progress.</summary>
internal sealed class CliRuntime
{
    /// <summary>Gets or sets the settings of the current run.</summary>
    public OutputSettings Settings { get; set; } = new();
}
