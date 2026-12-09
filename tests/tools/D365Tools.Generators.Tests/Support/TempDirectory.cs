// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;

namespace D365Tools.Generators.Tests.Support;

/// <summary>A unique temporary directory that is deleted on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "d365tools-gen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>Copies a fixture directory into a new temporary directory, without generated output.</summary>
    public static TempDirectory FromFixture(string name)
    {
        var temp = new TempDirectory();
        var source = TestPaths.Fixture(name);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = System.IO.Path.Combine(temp.Path, System.IO.Path.GetRelativePath(source, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            System.IO.File.Copy(file, target);
        }

        return temp;
    }

    public string File(string relative) => System.IO.Path.Combine(Path, relative);

    public void Write(string relative, string content)
    {
        var path = File(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
    }

    public string Read(string relative) => System.IO.File.ReadAllText(File(relative));

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
