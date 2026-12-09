// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Support;

/// <summary>
/// Golden-file assertions against <c>Expected/</c>. Set <c>D365TOOLS_UPDATE_EXPECTED=1</c> to write the actual
/// output into the expected files instead of comparing; review the diff before committing.
/// </summary>
internal static class Golden
{
    public static bool Updating => Environment.GetEnvironmentVariable("D365TOOLS_UPDATE_EXPECTED") == "1";

    /// <summary>Compares one text with <c>Expected/&lt;relative&gt;</c>.</summary>
    public static void AssertText(string relative, string actual)
    {
        var path = TestPaths.Expected(relative);
        if (Updating)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            return;
        }

        Assert.IsTrue(File.Exists(path), $"Missing expected file {path}; run with D365TOOLS_UPDATE_EXPECTED=1.");
        Assert.AreEqual(File.ReadAllText(path), actual, $"Output differs from {path}.");
    }

    /// <summary>Compares every file below <paramref name="actualDirectory"/> with <c>Expected/&lt;name&gt;</c>, both ways.</summary>
    public static void AssertDirectory(string name, string actualDirectory)
    {
        var expectedDirectory = TestPaths.Expected(name);
        if (Updating && Directory.Exists(expectedDirectory))
        {
            Directory.Delete(expectedDirectory, recursive: true);
        }

        var actual = RelativeFiles(actualDirectory);
        foreach (var file in actual)
        {
            AssertText(Path.Combine(name, file), File.ReadAllText(Path.Combine(actualDirectory, file)));
        }

        CollectionAssert.AreEqual(RelativeFiles(expectedDirectory), actual, "The set of generated files differs.");
    }

    private static string[] RelativeFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();
}
