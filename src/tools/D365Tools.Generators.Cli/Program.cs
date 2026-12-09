// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Generators.Hosting;

namespace D365Tools.Generators.Cli;

/// <summary>Entry point of the generator command line.</summary>
public static class Program
{
    /// <summary>Runs the generators; see <see cref="GeneratorHost"/> for arguments and exit codes.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The process exit code.</returns>
    public static int Main(string[] args) =>
        GeneratorHost.CreateDefault(Console.Out).Run(args, Directory.GetCurrentDirectory());
}
