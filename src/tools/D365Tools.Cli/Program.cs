// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;

namespace D365Tools.Cli;

/// <summary>Entry point of the <c>dvt</c> command line.</summary>
internal static class Program
{
    /// <summary>Runs the command line; see <see cref="ExitCodes"/> for the exit codes.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The process exit code.</returns>
    public static Task<int> Main(string[] args)
    {
        var environment = new ProcessEnvironmentVariables();
        var streams = CliStreams.ForConsole(Console.Out, Console.Error, Console.IsErrorRedirected, environment);
        return CliApplication.RunAsync(args, streams, environment, CancellationToken.None);
    }
}
