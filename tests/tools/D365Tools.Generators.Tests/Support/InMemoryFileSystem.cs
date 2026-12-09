// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.Tests.Support;

/// <summary>A dictionary-backed file system rooted at <see cref="Root"/>; records writes and deletions.</summary>
internal sealed class InMemoryFileSystem : IFileSystem
{
    public const string Root = "/work";

    private readonly SortedDictionary<string, string> _files = new(StringComparer.Ordinal);

    public List<string> Written { get; } = [];

    public List<string> Deleted { get; } = [];

    public static string PathOf(string relative) => Path.Combine(Root, relative);

    public InMemoryFileSystem With(string relative, string content)
    {
        _files[PathOf(relative)] = content;
        return this;
    }

    public string? Content(string relative) => _files.GetValueOrDefault(PathOf(relative));

    public bool FileExists(string path) => _files.ContainsKey(path);

    public string ReadAllText(string path) => _files[path];

    public void WriteAllText(string path, string content)
    {
        _files[path] = content;
        Written.Add(Path.GetRelativePath(Root, path));
    }

    public void DeleteFile(string path)
    {
        _files.Remove(path);
        Deleted.Add(Path.GetRelativePath(Root, path));
    }

    public IEnumerable<string> EnumerateFiles(string directory) =>
        _files.Keys.Where(path => path.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal)).ToArray();
}
