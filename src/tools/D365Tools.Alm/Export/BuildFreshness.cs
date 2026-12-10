// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm.Export;

/// <summary>
/// The build precondition of an export: every build output exists and is newer than every source file. The check runs
/// no build itself; the project's task runner builds, this check refuses to export an outdated build.
/// </summary>
public static class BuildFreshness
{
    private static readonly HashSet<string> _skipped = new(StringComparer.Ordinal) { "bin", "obj", "node_modules", "dist" };

    /// <summary>Checks the outputs against the source folders.</summary>
    /// <param name="artifacts">The build outputs.</param>
    /// <param name="sourceFolders">The folders with the sources of the outputs.</param>
    /// <exception cref="D365Exception">An output is missing (<see cref="AlmErrorKeys.BuildOutputMissing"/>) or older than a source file (<see cref="AlmErrorKeys.BuildStale"/>).</exception>
    public static void Check(BuildArtifacts artifacts, IReadOnlyList<string> sourceFolders)
    {
        var outputs = artifacts.OutputFiles();
        var missing = outputs.FirstOrDefault(output => !File.Exists(output));
        if (missing is not null)
        {
            throw new D365Exception(AlmErrorKeys.BuildOutputMissing, new TranslationArgument("path", missing));
        }

        if (outputs.Count == 0)
        {
            return;
        }

        var oldest = outputs.MinBy(File.GetLastWriteTimeUtc)!;
        var newest = sourceFolders.SelectMany(SourceFiles).MaxBy(File.GetLastWriteTimeUtc);
        if (newest is not null && File.GetLastWriteTimeUtc(newest) > File.GetLastWriteTimeUtc(oldest))
        {
            throw new D365Exception(
                AlmErrorKeys.BuildStale,
                new TranslationArgument("output", oldest),
                new TranslationArgument("source", newest));
        }
    }

    private static IEnumerable<string> SourceFiles(string folder) =>
        Directory.EnumerateFiles(folder)
            .Concat(Directory.EnumerateDirectories(folder)
                .Where(directory => !IsSkipped(Path.GetFileName(directory)))
                .SelectMany(SourceFiles));

    private static bool IsSkipped(string name) => name.StartsWith('.') || _skipped.Contains(name);
}
