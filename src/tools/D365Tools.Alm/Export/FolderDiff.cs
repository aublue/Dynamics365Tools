// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace D365Tools.Alm.Export;

/// <summary>The file-level difference of two folders, paths relative with <c>/</c>, each list ordered.</summary>
/// <param name="Added">Files only in the new folder.</param>
/// <param name="Changed">Files in both with different content.</param>
/// <param name="Removed">Files only in the old folder.</param>
public sealed record FolderDiff(IReadOnlyList<string> Added, IReadOnlyList<string> Changed, IReadOnlyList<string> Removed)
{
    /// <summary>The placeholder file that keeps an empty folder in git; never compared or removed.</summary>
    public const string KeepFile = ".gitkeep";

    /// <summary>Gets a value indicating whether the folders are equal.</summary>
    public bool IsEmpty => Added.Count + Changed.Count + Removed.Count == 0;

    /// <summary>Compares a new folder with an old one; a missing old folder counts as empty.</summary>
    /// <param name="newFolder">The new folder.</param>
    /// <param name="oldFolder">The old folder.</param>
    /// <returns>The difference.</returns>
    public static FolderDiff Compare(string newFolder, string oldFolder)
    {
        var fresh = Files(newFolder);
        var old = Files(oldFolder);
        return new FolderDiff(
            fresh.Except(old).ToList(),
            fresh.Intersect(old).Where(file => !SameContent(newFolder, oldFolder, file)).ToList(),
            old.Except(fresh).ToList());
    }

    /// <summary>Makes the old folder equal to the new one by copying added and changed files and deleting removed ones.</summary>
    /// <param name="newFolder">The new folder.</param>
    /// <param name="oldFolder">The folder to update.</param>
    public void Apply(string newFolder, string oldFolder)
    {
        foreach (var file in Added.Concat(Changed))
        {
            var target = Path.Combine(oldFolder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(newFolder, file), target, overwrite: true);
        }

        foreach (var file in Removed)
        {
            File.Delete(Path.Combine(oldFolder, file));
        }
    }

    private static List<string> Files(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        // Stryker disable once String : an empty search pattern matches every file, like "*".
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories);
        return files
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(file => Path.GetFileName(file) != KeepFile)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static bool SameContent(string newFolder, string oldFolder, string file) =>
        File.ReadAllBytes(Path.Combine(newFolder, file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(oldFolder, file)));
}
