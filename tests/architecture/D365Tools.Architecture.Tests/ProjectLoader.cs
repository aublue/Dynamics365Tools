// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace D365Tools.Architecture.Tests;

/// <summary>Reads project files as XML. No MSBuild evaluation is needed for the rules in this repository.</summary>
internal static class ProjectLoader
{
    private static readonly string[] IgnoredDirectories =
    [
        "bin", "obj", "node_modules", ".git", ".claude", "spikes", "StrykerOutput", "reports",
    ];

    public static string FindRepositoryRoot(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Dynamics365Tools.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"No repository root found above '{start}'.");
    }

    public static IReadOnlyList<ProjectModel> LoadAll(string root, string pattern = "*.csproj")
    {
        return EnumerateFiles(root, pattern).Select(Load).ToList();
    }

    public static ProjectModel Load(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        var document = XDocument.Load(fullPath);
        return new ProjectModel(
            fullPath,
            ReadTargetFrameworks(document),
            ReadItems(document, "PackageReference", static include => include),
            ReadItems(document, "ProjectReference", include => ResolvePath(directory, include)));
    }

    private static IEnumerable<string> EnumerateFiles(string directory, string pattern)
    {
        var files = Directory.EnumerateFiles(directory, pattern);
        var subdirectories = Directory.EnumerateDirectories(directory)
            .Where(sub => !IgnoredDirectories.Contains(Path.GetFileName(sub)));
        return files.Concat(subdirectories.SelectMany(sub => EnumerateFiles(sub, pattern)));
    }

    private static string ResolvePath(string directory, string include)
    {
        return Path.GetFullPath(Path.Combine(directory, include.Replace('\\', '/')));
    }

    private static List<string> ReadTargetFrameworks(XDocument document)
    {
        return document.Descendants()
            .Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
            .SelectMany(element => element.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToList();
    }

    private static List<ReferenceItem> ReadItems(XDocument document, string elementName, Func<string, string> map)
    {
        return document.Descendants()
            .Where(element => element.Name.LocalName == elementName && element.Attribute("Include") is not null)
            .Select(element => new ReferenceItem(
                map(element.Attribute("Include")!.Value),
                $"{element.Parent?.Attribute("Condition")?.Value} {element.Attribute("Condition")?.Value}".Trim()))
            .ToList();
    }
}
