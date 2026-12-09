// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;

namespace D365Tools.Generators.IO;

/// <summary>Paths relative to a configuration directory, always with <c>/</c> separators.</summary>
public static class RelativePath
{
    /// <summary>Returns <paramref name="path"/> relative to <paramref name="root"/> with <c>/</c> separators.</summary>
    /// <param name="root">The base directory.</param>
    /// <param name="path">An absolute path.</param>
    /// <returns>The relative path.</returns>
    public static string From(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>Resolves a relative path against <paramref name="root"/>.</summary>
    /// <param name="root">The base directory.</param>
    /// <param name="relative">A relative path with <c>/</c> or platform separators.</param>
    /// <returns>The full, normalized path.</returns>
    public static string Resolve(string root, string relative) => Path.GetFullPath(Path.Combine(root, relative));

    /// <summary>Normalizes a relative path: <c>/</c> separators, no <c>.</c> segments, no trailing separator.</summary>
    /// <param name="root">The base directory.</param>
    /// <param name="relative">The relative path.</param>
    /// <returns>The normalized path; <c>.</c> for the base directory itself.</returns>
    public static string Normalize(string root, string relative) =>
        From(root, Path.TrimEndingDirectorySeparator(Resolve(root, relative)));

    /// <summary>Appends a file name to a normalized relative directory.</summary>
    /// <param name="directory">The directory from <see cref="Normalize"/>.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The relative file path.</returns>
    public static string Combine(string directory, string fileName) =>
        directory == "." ? fileName : directory + "/" + fileName;

    /// <summary>Checks whether a relative path stays inside its base directory.</summary>
    /// <param name="root">The base directory.</param>
    /// <param name="relative">The relative path.</param>
    /// <returns><see langword="true"/> when the path is the base directory or below it.</returns>
    public static bool StaysInside(string root, string relative)
    {
        var resolved = Normalize(root, relative);
        return resolved != ".." && !resolved.StartsWith("../", System.StringComparison.Ordinal);
    }
}
