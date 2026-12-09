// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.Output;

/// <summary>What happens to one file.</summary>
public enum FileChangeKind
{
    /// <summary>The file does not exist yet.</summary>
    Create,

    /// <summary>The file exists with different content.</summary>
    Update,

    /// <summary>The file is a stale generated file in an owned directory.</summary>
    Delete,
}

/// <summary>A pending change.</summary>
/// <param name="Path">The path relative to the configuration directory.</param>
/// <param name="Kind">The kind of change.</param>
/// <param name="Content">The new content; <see langword="null"/> for deletions.</param>
public sealed record FileChange(string Path, FileChangeKind Kind, string? Content);

/// <summary>
/// Compares generated files with the disk. Only changed files are written, and only files that carry the
/// generated-file header are deleted, so hand-written files in an output directory are never touched.
/// </summary>
public sealed class OutputSynchronizer
{
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the synchronizer.</summary>
    /// <param name="fileSystem">The file system.</param>
    public OutputSynchronizer(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Computes the changes, sorted ordinally by path.</summary>
    /// <param name="root">The configuration directory.</param>
    /// <param name="files">The generated files.</param>
    /// <param name="ownedDirectories">The output directories of the modules, relative to <paramref name="root"/>.</param>
    /// <returns>The changes; empty when the disk is up to date.</returns>
    public IReadOnlyList<FileChange> Plan(string root, IReadOnlyList<GeneratedFile> files, IEnumerable<string> ownedDirectories)
    {
        var produced = files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        var stale = ownedDirectories
            .SelectMany(directory => _fileSystem.EnumerateFiles(RelativePath.Resolve(root, directory)))
            .Select(path => RelativePath.From(root, path))
            .Distinct(StringComparer.Ordinal)
            .Where(path => !produced.Contains(path) && GeneratedHeader.IsGenerated(_fileSystem.ReadAllText(RelativePath.Resolve(root, path))))
            .Select(path => new FileChange(path, FileChangeKind.Delete, null));
        return files
            .Select(file => Compare(root, file))
            .OfType<FileChange>()
            .Concat(stale)
            .OrderBy(change => change.Path, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Applies changes to the disk.</summary>
    /// <param name="root">The configuration directory.</param>
    /// <param name="changes">The changes from <see cref="Plan"/>.</param>
    public void Apply(string root, IEnumerable<FileChange> changes)
    {
        foreach (var change in changes)
        {
            var path = RelativePath.Resolve(root, change.Path);
            if (change.Content is null)
            {
                _fileSystem.DeleteFile(path);
            }
            else
            {
                _fileSystem.WriteAllText(path, change.Content);
            }
        }
    }

    private FileChange? Compare(string root, GeneratedFile file)
    {
        var path = RelativePath.Resolve(root, file.Path);
        if (!_fileSystem.FileExists(path))
        {
            return new FileChange(file.Path, FileChangeKind.Create, file.Content);
        }

        return _fileSystem.ReadAllText(path) == file.Content ? null : new FileChange(file.Path, FileChangeKind.Update, file.Content);
    }
}
