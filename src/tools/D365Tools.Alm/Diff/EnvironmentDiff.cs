// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Alm.Export;
using D365Tools.Alm.Push;

namespace D365Tools.Alm.Diff;

/// <summary>What <c>env diff</c> compares.</summary>
/// <param name="SolutionFolder">The unpacked developer solution in the repository.</param>
/// <param name="Artifacts">The build outputs: plug-in assemblies (matched to manifests by name) and web resources.</param>
/// <param name="Manifests">The registration manifests.</param>
public sealed record EnvDiffRequest(string SolutionFolder, BuildArtifacts Artifacts, IReadOnlyList<string> Manifests);

/// <summary>The differences between the repository and the environment.</summary>
/// <param name="SolutionName">The solution.</param>
/// <param name="Solution">How the repository folder differs from a fresh export.</param>
/// <param name="Plugins">The registration changes a push would make.</param>
/// <param name="WebResources">The built web resources whose content differs from the environment or that are missing there.</param>
public sealed record EnvDiffResult(string SolutionName, FolderDiff Solution, IReadOnlyList<PlanItem> Plugins, IReadOnlyList<string> WebResources)
{
    /// <summary>Gets a value indicating whether anything differs.</summary>
    public bool HasDifferences => !Solution.IsEmpty || Plugins.Count > 0 || WebResources.Count > 0;

    /// <summary>The assembly content of a manifest's assembly, when it is among the build outputs.</summary>
    /// <param name="artifacts">The build outputs.</param>
    /// <param name="assemblyName">The assembly name.</param>
    /// <returns>The path; <see langword="null"/> when not built.</returns>
    internal static string? AssemblyPath(BuildArtifacts artifacts, string assemblyName) =>
        artifacts.PluginAssemblies.FirstOrDefault(plugin => plugin.Name == assemblyName)?.Path;
}
