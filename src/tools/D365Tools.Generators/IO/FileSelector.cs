// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Generators.IO;

/// <summary>
/// Selects files below a directory by globs. Globs starting with <c>!</c> exclude files. Build and tool folders
/// (<c>bin</c>, <c>obj</c>, <c>node_modules</c>, <c>.git</c>) and the given excluded directories are skipped.
/// </summary>
public sealed class FileSelector
{
    private static readonly string[] SkippedFolders = ["bin", "obj", "node_modules", ".git"];

    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the selector.</summary>
    /// <param name="fileSystem">The file system.</param>
    public FileSelector(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Returns the matching files.</summary>
    /// <param name="root">The base directory.</param>
    /// <param name="globs">The include and <c>!</c>-prefixed exclude globs, relative to <paramref name="root"/>.</param>
    /// <param name="excludedDirectories">Directories, relative to <paramref name="root"/>, to skip.</param>
    /// <returns>The absolute paths.</returns>
    public IReadOnlyList<string> Select(string root, IEnumerable<string> globs, IEnumerable<string> excludedDirectories)
    {
        var patterns = globs.ToArray();
        var includes = patterns.Where(glob => !glob.StartsWith('!')).Select(glob => new GlobPattern(glob)).ToArray();
        var excludes = patterns.Where(glob => glob.StartsWith('!')).Select(glob => new GlobPattern(glob[1..])).ToArray();
        var skipped = excludedDirectories.Select(directory => directory.TrimEnd('/') + "/").ToArray();
        return _fileSystem.EnumerateFiles(root)
            .Select(path => (Path: path, Relative: RelativePath.From(root, path)))
            .Where(file => !IsSkipped(file.Relative, skipped)
                && includes.Any(glob => glob.IsMatch(file.Relative))
                && !excludes.Any(glob => glob.IsMatch(file.Relative)))
            .Select(file => file.Path)
            .ToArray();
    }

    private static bool IsSkipped(string relative, string[] skippedDirectories) =>
        relative.Split('/').SkipLast(1).Any(folder => SkippedFolders.Contains(folder))
        || skippedDirectories.Any(directory => relative.StartsWith(directory, StringComparison.Ordinal));
}
