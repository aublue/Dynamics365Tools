// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;

namespace D365Tools.Alm.Export;

/// <summary>A build output that replaces a file of the solution source at pack time.</summary>
/// <param name="Map">The file inside the solution folder, relative, with <c>/</c>.</param>
/// <param name="Built">The full path of the build output.</param>
public sealed record MappedBinary(string Map, string Built);

/// <summary>
/// Matches build outputs with the solution source. Only components the solution contains are matched, because a
/// developer solution holds a part of the project's web resources and assemblies.
/// </summary>
public static class MappedBinaries
{
    /// <summary>Finds the mapped files of a solution folder, plug-ins first, each group ordered by name.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="artifacts">The build outputs.</param>
    /// <returns>The mapped files.</returns>
    public static IReadOnlyList<MappedBinary> Find(string folder, BuildArtifacts artifacts)
    {
        var plugins = artifacts.PluginAssemblies
            .OrderBy(plugin => plugin.Name, StringComparer.Ordinal)
            .SelectMany(plugin => FindPlugin(folder, plugin));
        var webResources = artifacts.WebResourceNames()
            .Order(StringComparer.Ordinal)
            .Where(name => IsInSource(Path.Combine(folder, "WebResources", name)))
            .Select(name => new MappedBinary("WebResources/" + name, Path.Combine(artifacts.WebResourcesFolder!, name)));
        return [.. plugins, .. webResources];
    }

    /// <summary>The pack mapping entries, with targets relative to the solution folder.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="binaries">The mapped files.</param>
    /// <returns>The entries.</returns>
    public static IReadOnlyList<MappingEntry> ToMapping(string folder, IReadOnlyList<MappedBinary> binaries) =>
        binaries
            .Select(binary => new MappingEntry(binary.Map, Path.GetRelativePath(Path.GetFullPath(folder), Path.GetFullPath(binary.Built)).Replace('\\', '/')))
            .ToList();

    /// <summary>
    /// Removes exported binaries from a freshly unpacked solution: each must equal its build output, because the
    /// pack mapping puts the build output back.
    /// </summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="binaries">The mapped files.</param>
    /// <returns>The removed files, relative.</returns>
    /// <exception cref="D365Exception">An exported file differs from its build output (<see cref="AlmErrorKeys.BinaryMismatch"/>).</exception>
    public static IReadOnlyList<string> Detach(string folder, IReadOnlyList<MappedBinary> binaries)
    {
        var exported = binaries.Where(binary => File.Exists(Path.Combine(folder, binary.Map))).ToList();
        var mismatches = exported
            .Where(binary => !File.ReadAllBytes(Path.Combine(folder, binary.Map)).AsSpan().SequenceEqual(File.ReadAllBytes(binary.Built)))
            .Select(binary => binary.Map)
            .ToList();
        if (mismatches.Count > 0)
        {
            throw new D365Exception(AlmErrorKeys.BinaryMismatch, new TranslationArgument("files", string.Join(", ", mismatches)));
        }

        exported.ForEach(binary => File.Delete(Path.Combine(folder, binary.Map)));
        return exported.Select(binary => binary.Map).ToList();
    }

    private static IEnumerable<MappedBinary> FindPlugin(string folder, PluginAssemblyInput plugin)
    {
        var root = Path.Combine(folder, "PluginAssemblies");
        return (Directory.Exists(root) ? Directory.EnumerateDirectories(root) : [])
            .Order(StringComparer.Ordinal)
            .Where(directory => IsInSource(Path.Combine(directory, plugin.Name + ".dll")))
            .Take(1)
            .Select(directory => new MappedBinary($"PluginAssemblies/{Path.GetFileName(directory)}/{plugin.Name}.dll", plugin.Path));
    }

    private static bool IsInSource(string file) => File.Exists(file) || File.Exists(file + ".data.xml");
}
