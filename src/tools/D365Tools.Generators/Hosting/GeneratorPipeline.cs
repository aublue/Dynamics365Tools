// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.I18n;
using D365Tools.Generators.I18n.Rules;
using D365Tools.Generators.IO;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Hosting;

/// <summary>The files generated for one configuration and the directories the modules own.</summary>
/// <param name="Root">The configuration directory.</param>
/// <param name="Files">The generated files.</param>
/// <param name="OwnedDirectories">The output directories, relative to <paramref name="Root"/>.</param>
public sealed record GenerationOutput(string Root, IReadOnlyList<GeneratedFile> Files, IReadOnlyList<string> OwnedDirectories);

/// <summary>
/// Runs one configuration in memory: read the configuration and inputs, validate them, build the immutable model
/// and let every output module generate its files. Nothing is written here.
/// </summary>
public sealed class GeneratorPipeline
{
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the pipeline.</summary>
    /// <param name="fileSystem">The file system.</param>
    public GeneratorPipeline(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Generates the files of a configuration.</summary>
    /// <param name="configPath">The absolute path of <c>d365tools.config.json</c>.</param>
    /// <param name="diagnostics">Receives the problems found.</param>
    /// <returns>The output, or <see langword="null"/> when there are problems.</returns>
    public GenerationOutput? Run(string configPath, ICollection<Diagnostic> diagnostics)
    {
        var found = new List<Diagnostic>();
        var config = new ConfigReader(_fileSystem).Read(configPath, found);
        var root = Path.GetDirectoryName(configPath)!;
        var modules = config is null ? [] : ModuleFactory.Create(config, root);
        var i18n = config?.I18n is { } i18nConfig ? BuildI18n(root, i18nConfig, modules, found) : null;
        var metadata = config?.EarlyBound is { } earlyBound ? new SnapshotReader(_fileSystem).Read(root, earlyBound, found) : null;
        foreach (var diagnostic in found)
        {
            diagnostics.Add(diagnostic);
        }

        if (found.Count > 0)
        {
            return null;
        }

        return Generate(root, modules, new GenerationModel(i18n) { Metadata = metadata }, diagnostics);
    }

    private static GenerationOutput? Generate(string root, IReadOnlyList<IGeneratorModule> modules, GenerationModel model, ICollection<Diagnostic> diagnostics)
    {
        var files = modules.SelectMany(module => module.Generate(model)).ToArray();
        var conflicts = files
            .GroupBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => new Diagnostic(
                DiagnosticCodes.OutputPathConflict, $"More than one generator module writes \"{group.Key}\".", group.Key))
            .ToArray();
        foreach (var conflict in conflicts)
        {
            diagnostics.Add(conflict);
        }

        return conflicts.Length > 0
            ? null
            : new GenerationOutput(root, files, modules.Select(module => module.OutputDirectory).ToArray());
    }

    private I18nModel? BuildI18n(string root, I18nConfig config, IReadOnlyList<IGeneratorModule> modules, List<Diagnostic> found)
    {
        var reader = new ResourceFileReader(_fileSystem);
        var languages = config.Languages.Where(language => language != config.DefaultLanguage).Prepend(config.DefaultLanguage);
        var resources = languages.Select(language => reader.Read(root, config.Source, language, found)).ToArray();
        if (found.Count > 0)
        {
            return null;
        }

        var sources = new I18nSources(resources!);
        var problems = Rules(root, config, modules).SelectMany(rule => rule.Check(sources)).ToArray();
        found.AddRange(problems);
        return problems.Length == 0 ? I18nModelBuilder.Build(sources) : null;
    }

    private IEnumerable<II18nRule> Rules(string root, I18nConfig config, IReadOnlyList<IGeneratorModule> modules)
    {
        var referenceFiles = new FileSelector(_fileSystem)
            .Select(root, config.References, modules.Select(module => module.OutputDirectory));
        var usage = new ReferenceIndex(
            referenceFiles.Select(_fileSystem.ReadAllText).Where(content => !GeneratedHeader.IsGenerated(content)),
            modules.OfType<IKeyReferenceNaming>().ToArray());
        return
        [
            new KeyFormatRule(config.CSharp?.KeysClass),
            new DuplicateKeyRule(),
            new KeyConflictRule(),
            new MissingTranslationRule(),
            new PlaceholderRule(),
            new UnusedKeyRule(usage),
        ];
    }
}
