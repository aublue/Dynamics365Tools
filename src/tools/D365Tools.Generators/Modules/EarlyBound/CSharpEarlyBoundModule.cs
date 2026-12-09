// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.IO;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>
/// Generates early-bound C# from the metadata snapshot: one class per table, one enum with converter per choice
/// in use, a request and response class per custom API, and a shared project (<c>.projitems</c>) that lists the
/// files. The output only uses C# 7.3 features and no reflection, and compiles against both flavours of the
/// Dataverse SDK (net462 plug-ins and modern .NET tools).
/// </summary>
public sealed class CSharpEarlyBoundModule : IGeneratorModule
{
    private readonly EarlyBoundConfig _config;
    private readonly EarlyBoundCSharpConfig _csharp;

    /// <summary>Creates the module.</summary>
    /// <param name="config">The early-bound settings.</param>
    /// <param name="csharp">The output settings, with a normalized output directory.</param>
    public CSharpEarlyBoundModule(EarlyBoundConfig config, EarlyBoundCSharpConfig csharp)
    {
        _config = config;
        _csharp = csharp;
    }

    /// <inheritdoc/>
    public string OutputDirectory => _csharp.Output;

    /// <inheritdoc/>
    public IEnumerable<GeneratedFile> Generate(GenerationModel model)
    {
        if (model.Metadata is not { } snapshot)
        {
            return [];
        }

        var plan = EarlyBoundPlanBuilder.Build(snapshot, _config.LabelLanguage);
        var sources = plan.Tables.Select(table => Source("Tables", table.ClassName, TableWriter.Write(table, _csharp.Namespace, _config.LabelLanguage)))
            .Concat(plan.Enums.Select(plan => Source("OptionSets", plan.Name, OptionSetWriter.Write(plan, _csharp.Namespace))))
            .Concat(plan.Messages.Select(message => Source("Messages", message.RequestName, MessageWriter.Write(message, _csharp.Namespace))))
            .Concat(_csharp.ProxyTypesAssembly ? [(Path: "ProxyTypes.g.cs", Content: ProxyTypes())] : [])
            .OrderBy(source => source.Path, StringComparer.Ordinal)
            .ToArray();
        return sources
            .Prepend((Path: _csharp.ProjectFile, Content: ProjectItems(sources.Select(source => source.Path))))
            .Select(source => new GeneratedFile(RelativePath.Combine(_csharp.Output, source.Path), source.Content));
    }

    private static (string Path, string Content) Source(string folder, string name, string content) => ($"{folder}/{name}.g.cs", content);

    private static string ProxyTypes() =>
        new CodeWriter(4)
            .Line("// Marks the importing assembly as the one that holds the early-bound types, so the SDK maps rows and")
            .Line("// messages to them. Import the shared project into exactly one assembly per process: one plug-in")
            .Line("// assembly, or one model assembly that the other projects of a tool reference.")
            .Line($"[assembly: {Sdk.Namespace}Client.ProxyTypesAssembly]")
            .ToString();

    private string ProjectItems(IEnumerable<string> files)
    {
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(_csharp.Namespace)).AsSpan(0, 16));
        var builder = new StringBuilder()
            .Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n")
            .Append("<!--\n")
            .Append(GeneratedHeader.Text.TrimEnd('\n'))
            .Append("\n//   Import this file into a project: <Import Project=\"...\" Label=\"Shared\" />\n")
            .Append("-->\n")
            .Append("<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n")
            .Append("  <PropertyGroup>\n")
            .Append("    <HasSharedItems>true</HasSharedItems>\n")
            .Append("    <SharedGUID>").Append(id.ToString()).Append("</SharedGUID>\n")
            .Append("  </PropertyGroup>\n")
            .Append("  <PropertyGroup Label=\"Configuration\">\n")
            .Append("    <Import_RootNamespace>").Append(_csharp.Namespace).Append("</Import_RootNamespace>\n")
            .Append("  </PropertyGroup>\n")
            .Append("  <ItemGroup>\n");
        foreach (var file in files)
        {
            builder.Append("    <Compile Include=\"$(MSBuildThisFileDirectory)").Append(file).Append("\" />\n");
        }

        return builder.Append("  </ItemGroup>\n</Project>\n").ToString();
    }
}
