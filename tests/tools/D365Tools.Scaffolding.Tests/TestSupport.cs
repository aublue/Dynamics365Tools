// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Scaffolding.Tests;

/// <summary>Project files held in memory.</summary>
internal sealed class MemoryFiles : IProjectFiles
{
    public Dictionary<string, string> Files { get; } = [];

    public bool Exists(string path) => Files.ContainsKey(path);

    public string ReadAllText(string path) => Files[path];

    public void WriteAllText(string path, string content) => Files[path] = content;
}

/// <summary>Locates the repository and loads the project template.</summary>
internal static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string TemplateDirectory => Path.Combine(Root, "templates", "dataverse-project");

    /// <summary>The template project in memory, without build output and dependencies.</summary>
    public static MemoryFiles Template()
    {
        var files = new MemoryFiles();
        foreach (var path in Directory.EnumerateFiles(TemplateDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(TemplateDirectory, path).Replace('\\', '/');
            if (IsSource(relative))
            {
                files.Files[relative] = File.ReadAllText(path);
            }
        }

        return files;
    }

    public static bool IsSource(string relativePath) =>
        !relativePath.Split('/').Any(segment => segment is "node_modules" or "bin" or "obj" or "dist" or "coverage")
        && !relativePath.EndsWith(".snk", StringComparison.Ordinal);

    public static ProjectContext Project(MemoryFiles files) => ProjectContext.Open(files);

    private static string FindRoot()
    {
        for (var directory = AppContext.BaseDirectory; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(Path.Combine(directory, "Dynamics365Tools.slnx")))
            {
                return directory;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}

internal static class Assertions
{
    /// <summary>Runs an action that must fail with a keyed error; returns the key and the placeholder values.</summary>
    public static (string Code, string Arguments) Fails(Action action)
    {
        var error = Assert.ThrowsExactly<D365Exception>(action).Error;
        return (error.ErrorCode, string.Join("; ", error.Arguments.Select(argument => argument.Name + "=" + argument.Value)));
    }

    public static string Code(Action action) => Fails(action).Code;
}
