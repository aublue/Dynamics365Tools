// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Connection.Platform;

/// <summary>Runs an external program and captures its standard output; substituted in tests.</summary>
public interface IProcessRunner
{
    /// <summary>Runs a program to completion.</summary>
    /// <param name="fileName">The program, looked up on PATH.</param>
    /// <param name="arguments">The arguments, passed without shell interpretation.</param>
    /// <param name="cancellationToken">Cancels the wait for the program.</param>
    /// <returns>The exit code and standard output; exit code <see cref="ProcessResult.NotStarted"/> when the program cannot be started.</returns>
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>The outcome of a program run.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="StandardOutput">The captured standard output.</param>
public sealed record ProcessResult(int ExitCode, string StandardOutput)
{
    /// <summary>The exit code reported when the program could not be started (for example, not installed).</summary>
    public const int NotStarted = -1;

    /// <summary>Returns the exit code only, so captured output (which may be a secret) never reaches a log.</summary>
    /// <returns>A description without the output.</returns>
    public override string ToString() => $"ProcessResult(ExitCode={ExitCode})";
}
