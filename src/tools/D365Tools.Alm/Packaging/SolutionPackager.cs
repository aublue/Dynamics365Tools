// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm.Packaging;

/// <summary>Packs and unpacks solution zips.</summary>
public interface ISolutionPackager
{
    /// <summary>Unpacks a solution with its managed and unmanaged parts.</summary>
    /// <param name="zipFile">The unmanaged zip; the managed zip lies next to it as <c>&lt;name&gt;_managed.zip</c>.</param>
    /// <param name="folder">The empty target folder.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the folder is written.</returns>
    Task UnpackAsync(string zipFile, string folder, CancellationToken cancellationToken);

    /// <summary>Packs the unmanaged solution, replacing mapped files with build outputs.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="zipFile">The zip to write.</param>
    /// <param name="mapFile">The mapping file; <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the zip is written.</returns>
    Task PackUnmanagedAsync(string folder, string zipFile, string? mapFile, CancellationToken cancellationToken);
}

/// <summary>
/// Runs the solution packager of the Power Platform CLI as a local .NET tool (<c>dotnet tool run pac</c>), which works
/// on Linux for pack and unpack. The tool must be listed in the project's tool manifest.
/// </summary>
public sealed class PacSolutionPackager : ISolutionPackager
{
    private readonly IProcessRunner _runner;

    /// <summary>Creates the packager.</summary>
    /// <param name="runner">Runs the tool.</param>
    public PacSolutionPackager(IProcessRunner runner)
    {
        _runner = runner;
    }

    /// <inheritdoc/>
    public Task UnpackAsync(string zipFile, string folder, CancellationToken cancellationToken) =>
        RunAsync(["solution", "unpack", "--zipfile", zipFile, "--folder", folder, "--packagetype", "Both"], cancellationToken);

    /// <inheritdoc/>
    public Task PackUnmanagedAsync(string folder, string zipFile, string? mapFile, CancellationToken cancellationToken)
    {
        List<string> arguments = ["solution", "pack", "--zipfile", zipFile, "--folder", folder, "--packagetype", "Unmanaged"];
        if (mapFile is not null)
        {
            arguments.AddRange(["--map", mapFile]);
        }

        return RunAsync(arguments, cancellationToken);
    }

    private async Task RunAsync(List<string> arguments, CancellationToken cancellationToken)
    {
        var command = "pac " + arguments[0] + " " + arguments[1];
        var result = await _runner.RunAsync("dotnet", ["tool", "run", "pac", .. arguments], cancellationToken);
        if (result.ExitCode == ProcessResult.NotStarted)
        {
            throw new D365Exception(AlmErrorKeys.PackagerNotInstalled, new TranslationArgument("command", command));
        }

        if (result.ExitCode != 0)
        {
            throw new D365Exception(
                AlmErrorKeys.PackagerFailed,
                new TranslationArgument("command", command),
                new TranslationArgument("exitCode", result.ExitCode.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
