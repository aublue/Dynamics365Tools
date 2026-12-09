// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using D365Tools.Connection.Platform;

namespace D365Tools.Cli;

/// <summary>The writers of a run: results go to <see cref="Out"/>, errors and diagnostics to <see cref="Error"/>.</summary>
/// <param name="Out">Standard output.</param>
/// <param name="Error">Standard error.</param>
/// <param name="ColorAllowed">Whether the terminal and the environment allow colored output on <paramref name="Error"/>.</param>
internal sealed record CliStreams(TextWriter Out, TextWriter Error, bool ColorAllowed)
{
    /// <summary>Creates the streams of a console; color needs a terminal and no <c>NO_COLOR</c> variable.</summary>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="errorRedirected">Whether standard error is redirected.</param>
    /// <param name="environment">The process environment.</param>
    /// <returns>The streams.</returns>
    public static CliStreams ForConsole(TextWriter output, TextWriter error, bool errorRedirected, IEnvironmentVariables environment) =>
        new(output, error, !errorRedirected && environment.Read("NO_COLOR") is null);
}
