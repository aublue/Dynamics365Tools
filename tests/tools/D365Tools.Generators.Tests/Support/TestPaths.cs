// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;

namespace D365Tools.Generators.Tests.Support;

/// <summary>Locations in the source tree; golden files are read from and updated in the source tree.</summary>
internal static class TestPaths
{
    private static readonly Lazy<string> RepositoryRoot = new(FindRepositoryRoot);

    public static string Root => RepositoryRoot.Value;

    public static string Fixture(string name) => Path.Combine(Root, "tests", "fixtures", "generator", name);

    public static string Expected(string name) =>
        Path.Combine(Root, "tests", "tools", "D365Tools.Generators.Tests", "Expected", name);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Dynamics365Tools.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return directory.FullName;
    }
}
