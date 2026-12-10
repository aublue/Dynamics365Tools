// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace D365Tools.Cli;

/// <summary>The command tree of <c>dvt</c>.</summary>
internal sealed class CommandTree
{
    private readonly GlobalOptions _globals;
    private readonly AuthCommands _auth;
    private readonly GenCommand _gen;
    private readonly SolutionCommands _solution;
    private readonly PluginCommand _plugin;
    private readonly NewCommand _new;
    private readonly AlmCommands _alm;
    private readonly DataCommands _data;

    /// <summary>Creates the tree builder.</summary>
    /// <param name="globals">The global options.</param>
    /// <param name="auth">The <c>auth</c> commands.</param>
    /// <param name="gen">The <c>gen</c> command.</param>
    /// <param name="solution">The <c>solution</c> commands.</param>
    /// <param name="plugin">The <c>plugin</c> commands.</param>
    /// <param name="newCommand">The <c>new</c> commands.</param>
    /// <param name="alm">The ALM commands.</param>
    /// <param name="data">The configuration data commands.</param>
    public CommandTree(GlobalOptions globals, AuthCommands auth, GenCommand gen, SolutionCommands solution, PluginCommand plugin, NewCommand newCommand, AlmCommands alm, DataCommands data)
    {
        _data = data;
        _alm = alm;
        _plugin = plugin;
        _new = newCommand;
        _globals = globals;
        _auth = auth;
        _gen = gen;
        _solution = solution;
    }

    /// <summary>Creates the root command.</summary>
    /// <returns>The root command.</returns>
    public RootCommand Create()
    {
        var solution = _solution.Create();
        Array.ForEach(_alm.SolutionCommands(), solution.Subcommands.Add);
        var root = new RootCommand("dvt: command line for Dynamics 365 and Dataverse development.") { _auth.Create(), _gen.Create(), _new.Create(), _plugin.Create(), solution };
        Array.ForEach(_alm.RootCommands(), root.Subcommands.Add);
        root.Subcommands.Add(_data.Create());
        root.HelpName = "dvt";
        _globals.AddTo(root);
        return root;
    }
}

/// <summary>Runs one command line and turns every failure into an exit code.</summary>
internal static class CliApplication
{
    /// <summary>Runs the command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="streams">The writers.</param>
    /// <param name="environment">The process environment.</param>
    /// <param name="cancellationToken">Signals cancellation.</param>
    /// <param name="configure">Replaces services after the defaults are registered; a seam for tests.</param>
    /// <returns>The exit code, see <see cref="ExitCodes"/>.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Top-level handler: every failure becomes an error line and an exit code.")]
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        CliStreams streams,
        IEnvironmentVariables environment,
        CancellationToken cancellationToken,
        Action<IServiceCollection>? configure = null)
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        await using var services = CompositionRoot.Build(streams, environment, configure);
        var parsed = services.GetRequiredService<CommandTree>().Create().Parse(args.ToArray());
        services.GetRequiredService<CliRuntime>().Settings = services.GetRequiredService<GlobalOptions>().Read(parsed);
        var reporter = services.GetRequiredService<ErrorReporter>();
        if (parsed.Errors.Count > 0 && parsed.Action?.ClearsParseErrors != true)
        {
            return reporter.ReportUsage(parsed.Errors.Select(error => error.Message));
        }

        try
        {
            var configuration = new InvocationConfiguration { Output = streams.Out, Error = streams.Error, EnableDefaultExceptionHandler = false };
            return await parsed.InvokeAsync(configuration, cancellationToken);
        }
        catch (Exception exception)
        {
            return reporter.Report(exception);
        }
    }
}
