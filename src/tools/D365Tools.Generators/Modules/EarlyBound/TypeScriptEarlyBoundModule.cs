// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.IO;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>
/// Generates early-bound TypeScript from the metadata snapshot: one module per choice (an <c>as const</c> object
/// and a union type of its values), one per table (names, Web API names, form attribute types and the Web API
/// row type) and one per form (name constants and the form type of the form runtime), plus an index module.
/// Names are the ones the C# output uses, so both sides of a project read alike.
/// </summary>
public sealed class TypeScriptEarlyBoundModule : IGeneratorModule
{
    private readonly int _language;

    /// <summary>Creates the module.</summary>
    /// <param name="language">The LCID of the labels that name choice members and fill documentation comments.</param>
    /// <param name="output">The normalized output directory.</param>
    public TypeScriptEarlyBoundModule(int language, string output)
    {
        _language = language;
        OutputDirectory = output;
    }

    /// <inheritdoc/>
    public string OutputDirectory { get; }

    /// <inheritdoc/>
    public IEnumerable<GeneratedFile> Generate(GenerationModel model)
    {
        if (model.Metadata is not { } snapshot)
        {
            return [];
        }

        var plan = EarlyBoundPlanBuilder.Build(snapshot, _language);
        var tables = TypeScriptPlanBuilder.Build(plan);
        var sources = plan.Enums.Select(enumPlan => (Path: $"optionsets/{enumPlan.Name}.ts", Content: TypeScriptChoiceWriter.Write(enumPlan)))
            .Concat(tables.Select(table => (Path: $"tables/{table.Table.ClassName}.ts", Content: TypeScriptTableWriter.Write(table, _language))))
            .Concat(tables.SelectMany(table => table.Forms.Select(form => (Path: $"forms/{form.Name}.ts", Content: TypeScriptFormWriter.Write(table, form)))))
            .OrderBy(source => source.Path, StringComparer.Ordinal)
            .ToArray();
        return sources
            .Append((Path: "index.ts", Content: Index(sources.Select(source => source.Path))))
            .Select(source => new GeneratedFile(RelativePath.Combine(OutputDirectory, source.Path), source.Content));
    }

    private static string Index(IEnumerable<string> paths)
    {
        var writer = new CodeWriter(2).Line("// Re-exports every generated module.");
        foreach (var path in paths)
        {
            writer.Line($"export * from \"./{path}\";");
        }

        return writer.ToString();
    }
}
