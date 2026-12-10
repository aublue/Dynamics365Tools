// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

/// <summary>
/// Reference files for rendered output. Set <c>DVT_UPDATE_GOLDEN=1</c> to rewrite them from the current output and
/// review the diff; the files live in the test project folder <c>Golden</c>.
/// </summary>
internal static class Golden
{
    public static void Assert(string name, string actual)
    {
        var directory = Path.Combine(Repository.Root, "tests", "tools", "D365Tools.Scaffolding.Tests", "Golden");
        if (Environment.GetEnvironmentVariable("DVT_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, name + ".txt"), actual);
        }

        var expected = File.ReadAllText(Path.Combine(directory, name + ".txt"));
        Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(expected, actual, "Run with DVT_UPDATE_GOLDEN=1 if the change is intended: " + name);
    }

    public static string Content(ScaffoldPlan plan, string path) => plan.Operations.Single(operation => operation.Path == path).Content;
}
