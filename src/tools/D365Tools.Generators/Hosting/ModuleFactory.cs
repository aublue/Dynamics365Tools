// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.IO;
using D365Tools.Generators.Modules;
using D365Tools.Generators.Modules.EarlyBound;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Hosting;

/// <summary>Creates the output modules that a configuration switches on.</summary>
public static class ModuleFactory
{
    /// <summary>Creates the modules in a fixed order, with normalized output directories.</summary>
    /// <param name="config">The configuration.</param>
    /// <param name="root">The configuration directory.</param>
    /// <returns>The modules.</returns>
    public static IReadOnlyList<IGeneratorModule> Create(GeneratorConfig config, string root)
    {
        var modules = new List<IGeneratorModule>();
        if (config.I18n?.CSharp is { } csharp)
        {
            modules.Add(new CSharpI18nModule(csharp with { Output = RelativePath.Normalize(root, csharp.Output) }));
        }

        if (config.I18n?.TypeScript is { } typeScript)
        {
            modules.Add(new TypeScriptI18nModule(typeScript with { Output = RelativePath.Normalize(root, typeScript.Output) }));
        }

        if (config.EarlyBound is { CSharp: { } earlyBound })
        {
            modules.Add(new CSharpEarlyBoundModule(config.EarlyBound, earlyBound with { Output = RelativePath.Normalize(root, earlyBound.Output) }));
        }

        if (config.EarlyBound is { TypeScript: { } typeScriptModel })
        {
            modules.Add(new TypeScriptEarlyBoundModule(config.EarlyBound.LabelLanguage, RelativePath.Normalize(root, typeScriptModel.Output)));
        }

        return modules;
    }
}
