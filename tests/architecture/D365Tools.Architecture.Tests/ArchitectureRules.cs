// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace D365Tools.Architecture.Tests;

/// <summary>Architecture rules over the project graph. Each rule returns human-readable violations.</summary>
internal static class ArchitectureRules
{
    public const string CoreAssemblies = "Microsoft.CrmSdk.CoreAssemblies";
    public const string DataverseClient = "Microsoft.PowerPlatform.Dataverse.Client";

    private static readonly string[] MitRoots = ["src/runtime", "src/testing", "templates"];
    private static readonly string[] AgplRoots = ["src/tools"];

    /// <summary>No project graph may contain both Xrm SDK flavours for the same target framework.</summary>
    public static IEnumerable<string> FindSdkConflicts(IReadOnlyList<ProjectModel> projects)
    {
        return PerTargetFramework(projects)
            .Where(entry => entry.Packages.Contains(CoreAssemblies) && entry.Packages.Contains(DataverseClient))
            .Select(entry => $"{entry.Project.Path} ({entry.Tfm}) references both {CoreAssemblies} and {DataverseClient}.");
    }

    /// <summary>Modern targets (net5.0 and later) must use the Dataverse client, never the .NET Framework SDK.</summary>
    public static IEnumerable<string> FindCoreAssembliesOnModernTargets(IReadOnlyList<ProjectModel> projects)
    {
        return PerTargetFramework(projects)
            .Where(entry => IsModern(entry.Tfm) && entry.Packages.Contains(CoreAssemblies))
            .Select(entry => $"{entry.Project.Path} ({entry.Tfm}) references {CoreAssemblies}; use {DataverseClient}.");
    }

    /// <summary>MIT projects must not reference AGPL projects.</summary>
    public static IEnumerable<string> FindLicenseViolations(string root, IReadOnlyList<ProjectModel> projects)
    {
        return projects
            .Where(project => IsUnder(root, project.Path, MitRoots))
            .SelectMany(project => project.ProjectReferences
                .Where(reference => IsUnder(root, reference.Include, AgplRoots))
                .Select(reference => $"MIT project {project.Path} references AGPL project {reference.Include}."));
    }

    private static bool IsModern(string tfm)
    {
        return tfm.StartsWith("net", StringComparison.Ordinal)
            && tfm.Length > 3
            && char.IsDigit(tfm[3])
            && tfm.Contains('.', StringComparison.Ordinal);
    }

    private static bool IsUnder(string root, string path, IEnumerable<string> relativeRoots)
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return relativeRoots.Any(prefix => relative.StartsWith(prefix + "/", StringComparison.Ordinal));
    }

    private static IEnumerable<(ProjectModel Project, string Tfm, HashSet<string> Packages)> PerTargetFramework(
        IReadOnlyList<ProjectModel> projects)
    {
        var byPath = projects.ToDictionary(project => project.Path, StringComparer.Ordinal);
        return projects.SelectMany(project => project.TargetFrameworks.Select(tfm =>
            (project, tfm, Closure(project, tfm, byPath, new HashSet<string>(StringComparer.Ordinal)))));
    }

    private static HashSet<string> Closure(
        ProjectModel project,
        string tfm,
        Dictionary<string, ProjectModel> byPath,
        HashSet<string> visited)
    {
        var packages = new HashSet<string>(StringComparer.Ordinal);
        if (!visited.Add(project.Path))
        {
            return packages;
        }

        packages.UnionWith(project.Packages.Where(item => item.AppliesTo(tfm)).Select(item => item.Include));
        foreach (var reference in project.ProjectReferences.Where(item => item.AppliesTo(tfm)))
        {
            if (byPath.TryGetValue(reference.Include, out var target) && target.TargetFrameworks.Contains(tfm))
            {
                packages.UnionWith(Closure(target, tfm, byPath, visited));
            }
        }

        return packages;
    }
}
