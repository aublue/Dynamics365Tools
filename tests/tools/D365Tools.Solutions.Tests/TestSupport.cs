// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace D365Tools.Solutions.Tests;

/// <summary>A temporary directory, optionally filled with a copy of a fixture.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dvt-solutions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(string relative) => System.IO.Path.Combine(Path, relative);

    public string WriteText(string relative, string content, bool bom = false)
    {
        var full = Combine(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, [.. (bom ? new byte[] { 0xEF, 0xBB, 0xBF } : []), .. new UTF8Encoding(false).GetBytes(content)]);
        return full;
    }

    /// <summary>Copies <c>tests/fixtures/solutions/&lt;name&gt;</c> into a sub folder.</summary>
    public string CopyFixture(string name, string target)
    {
        var destination = Combine(target);
        CopyDirectory(Fixtures.Path(name), destination);
        return destination;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, System.IO.Path.Combine(destination, System.IO.Path.GetFileName(file)));
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, System.IO.Path.Combine(destination, System.IO.Path.GetFileName(directory)));
        }
    }
}

internal static class Fixtures
{
    public static string Path(string relative) => System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", relative);
}

internal static class Expect
{
    public static D365Exception Error(Action action, string key)
    {
        var exception = Assert.ThrowsExactly<D365Exception>(action);
        Assert.AreEqual(key, exception.ErrorCode);
        return exception;
    }

    public static string? Argument(D365Exception exception, string name) =>
        exception.Error.Arguments.TryGetValue(name, out var value) ? value as string : null;
}
