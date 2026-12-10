// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>A built plug-in assembly to put into the solution at pack time.</summary>
/// <param name="Name">The assembly name, without <c>.dll</c>.</param>
/// <param name="Path">The built file.</param>
public sealed record PluginAssemblyInput(string Name, string Path)
{
    /// <summary>Parses <c>name=path</c>.</summary>
    /// <param name="value">The option value.</param>
    /// <returns>The input.</returns>
    /// <exception cref="D365Exception">The value is not <c>name=path</c>.</exception>
    public static PluginAssemblyInput Parse(string value)
    {
        var separator = value.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0 || separator == value.Length - 1)
        {
            throw new D365Exception(SolutionErrorKeys.PluginSpecInvalid, new TranslationArgument("value", value));
        }

        return new PluginAssemblyInput(value[..separator], value[(separator + 1)..]);
    }
}

/// <summary>What goes into a pack mapping file.</summary>
/// <param name="SolutionFolder">The unpacked solution folder; mapping targets are written relative to it, as <c>pac solution pack --folder</c> resolves them.</param>
/// <param name="PluginAssemblies">The built plug-in assemblies.</param>
/// <param name="WebResourcesFolder">The webpack output folder with <c>registration-summary.json</c>, or <see langword="null"/>.</param>
public sealed record MappingRequest(string SolutionFolder, IReadOnlyList<PluginAssemblyInput> PluginAssemblies, string? WebResourcesFolder);

/// <summary>One mapping directive.</summary>
/// <param name="Map">The file inside the unpacked solution, relative, with <c>/</c>.</param>
/// <param name="To">The file to pack instead, relative to the solution folder, with <c>/</c>.</param>
public sealed record MappingEntry(string Map, string To);

/// <summary>Generates the mapping file of <c>pac solution pack --map</c>, so built binaries stay out of the solution source.</summary>
public static class PackMapping
{
    /// <summary>The name of the build output list in the web resource folder.</summary>
    public const string SummaryFileName = "registration-summary.json";

    /// <summary>Collects the directives, plug-in assemblies first, each group ordered by name (ordinal).</summary>
    /// <param name="request">The request.</param>
    /// <returns>The directives.</returns>
    /// <exception cref="D365Exception">An input does not match the solution folder or is missing.</exception>
    public static IReadOnlyList<MappingEntry> Build(MappingRequest request)
    {
        if (!Directory.Exists(request.SolutionFolder))
        {
            throw new D365Exception(SolutionErrorKeys.FolderNotFound, new TranslationArgument("path", request.SolutionFolder));
        }

        var entries = request.PluginAssemblies
            .OrderBy(plugin => plugin.Name, StringComparer.Ordinal)
            .Select(plugin => ForPlugin(request.SolutionFolder, plugin))
            .ToList();
        if (request.WebResourcesFolder is { } folder)
        {
            entries.AddRange(ForWebResources(request.SolutionFolder, folder));
        }

        return entries;
    }

    /// <summary>Renders the mapping file: UTF-8 without byte order mark, LF, one directive per line.</summary>
    /// <param name="entries">The directives.</param>
    /// <returns>The file content.</returns>
    public static string Render(IReadOnlyList<MappingEntry> entries)
    {
        var root = new XElement("Mapping", entries.Select(entry => new XElement("FileToFile", new XAttribute("map", entry.Map), new XAttribute("to", entry.To))));
        var settings = new XmlWriterSettings { Indent = true, NewLineChars = "\n", OmitXmlDeclaration = true };
        using var text = new StringWriter();
        using (var writer = XmlWriter.Create(text, settings))
        {
            root.WriteTo(writer);
        }

        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + text + "\n";
    }

    /// <summary>Builds the directives and writes the file, creating its folder.</summary>
    /// <param name="outFile">The mapping file.</param>
    /// <param name="request">The request.</param>
    /// <returns>The directives that were written.</returns>
    public static IReadOnlyList<MappingEntry> Write(string outFile, MappingRequest request)
    {
        var entries = Build(request);
        var directory = Path.GetDirectoryName(Path.GetFullPath(outFile))!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(outFile, Render(entries), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return entries;
    }

    private static MappingEntry ForPlugin(string solutionFolder, PluginAssemblyInput plugin)
    {
        var root = Path.Combine(solutionFolder, "PluginAssemblies");
        var directories = (Directory.Exists(root) ? Directory.EnumerateDirectories(root) : [])
            .Select(Path.GetFileName)
            .Where(directory => HoldsAssembly(root, directory!, plugin.Name))
            .ToList();
        if (directories.Count != 1)
        {
            var key = directories.Count == 0 ? SolutionErrorKeys.PluginNotFound : SolutionErrorKeys.PluginAmbiguous;
            throw new D365Exception(key, new TranslationArgument("name", plugin.Name));
        }

        return Entry(solutionFolder, $"PluginAssemblies/{directories[0]}/{plugin.Name}.dll", plugin.Path);
    }

    private static bool HoldsAssembly(string root, string directory, string name) =>
        File.Exists(Path.Combine(root, directory, name + ".dll"))
        || File.Exists(Path.Combine(root, directory, name + ".dll.data.xml"));

    private static List<MappingEntry> ForWebResources(string solutionFolder, string distFolder)
    {
        var resources = WebResourceSummary.Read(Path.Combine(distFolder, SummaryFileName));
        var duplicate = resources.GroupBy(resource => resource.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new D365Exception(SolutionErrorKeys.DuplicateWebResource, new TranslationArgument("name", duplicate.Key));
        }

        return resources
            .OrderBy(resource => resource.Name, StringComparer.Ordinal)
            .Select(resource => ForWebResource(solutionFolder, distFolder, resource))
            .ToList();
    }

    private static MappingEntry ForWebResource(string solutionFolder, string distFolder, WebResourceOutput resource)
    {
        var inSolution = Path.Combine(solutionFolder, "WebResources", resource.Name);
        if (!File.Exists(inSolution) && !File.Exists(inSolution + ".data.xml"))
        {
            throw new D365Exception(SolutionErrorKeys.WebResourceNotInSolution, new TranslationArgument("name", resource.Name));
        }

        return Entry(solutionFolder, "WebResources/" + resource.Name, Path.Combine(distFolder, resource.File));
    }

    private static MappingEntry Entry(string solutionFolder, string map, string built)
    {
        if (!File.Exists(built))
        {
            throw new D365Exception(SolutionErrorKeys.FileNotFound, new TranslationArgument("path", built));
        }

        var relative = Path.GetRelativePath(Path.GetFullPath(solutionFolder), Path.GetFullPath(built)).Replace('\\', '/');
        return new MappingEntry(map, relative);
    }
}
