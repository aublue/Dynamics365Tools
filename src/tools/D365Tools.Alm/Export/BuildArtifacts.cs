// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Solutions;

namespace D365Tools.Alm.Export;

/// <summary>The build outputs that belong into a solution: built plug-in assemblies and the web resource build output.</summary>
/// <param name="PluginAssemblies">The built plug-in assemblies.</param>
/// <param name="WebResourcesFolder">The web resource build output folder with <c>registration-summary.json</c>; <see langword="null"/> for none.</param>
public sealed record BuildArtifacts(IReadOnlyList<PluginAssemblyInput> PluginAssemblies, string? WebResourcesFolder)
{
    /// <summary>Gets no build outputs.</summary>
    public static BuildArtifacts None { get; } = new([], null);

    /// <summary>Lists the output files: the assemblies, then the summary and the web resources it names.</summary>
    /// <returns>The full paths.</returns>
    public IReadOnlyList<string> OutputFiles()
    {
        var files = PluginAssemblies.Select(plugin => plugin.Path).ToList();
        if (WebResourcesFolder is { } folder)
        {
            var summary = Path.Combine(folder, PackMapping.SummaryFileName);
            files.Add(summary);
            files.AddRange(File.Exists(summary) ? WebResourceNames().Select(name => Path.Combine(folder, name)) : []);
        }

        return files;
    }

    /// <summary>Reads the web resource names of the summary.</summary>
    /// <returns>The names; empty without a web resource folder.</returns>
    public IReadOnlyList<string> WebResourceNames() =>
        WebResourcesFolder is { } folder ? WebResourceSummary.Read(Path.Combine(folder, PackMapping.SummaryFileName)) : Array.Empty<string>();
}
