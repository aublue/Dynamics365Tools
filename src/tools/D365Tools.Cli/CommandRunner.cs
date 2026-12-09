// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>What a command handler works with.</summary>
/// <param name="Result">The parse result with the option and argument values.</param>
/// <param name="Output">The output of the run.</param>
/// <param name="CancellationToken">Signals cancellation.</param>
internal sealed record CommandContext(ParseResult Result, CliOutput Output, CancellationToken CancellationToken);

/// <summary>Binds command handlers: reads the global options and prepares the output before a handler runs.</summary>
internal sealed class CommandRunner
{
    private readonly GlobalOptions _globals;
    private readonly CliRuntime _runtime;
    private readonly CliStreams _streams;
    private readonly ITranslator _translator;

    /// <summary>Creates the runner.</summary>
    /// <param name="globals">The global options.</param>
    /// <param name="runtime">The settings of the current run.</param>
    /// <param name="streams">The writers.</param>
    /// <param name="translator">Translates diagnostics.</param>
    public CommandRunner(GlobalOptions globals, CliRuntime runtime, CliStreams streams, ITranslator translator)
    {
        _globals = globals;
        _runtime = runtime;
        _streams = streams;
        _translator = translator;
    }

    /// <summary>Sets the handler of a command; the handler returns the exit code.</summary>
    /// <param name="command">The command.</param>
    /// <param name="handler">The handler.</param>
    public void Bind(Command command, Func<CommandContext, Task<int>> handler) =>
        command.SetAction((result, cancellationToken) =>
        {
            var settings = _globals.Read(result);
            _runtime.Settings = settings;
            return handler(new CommandContext(result, new CliOutput(_streams, settings, _translator), cancellationToken));
        });
}
