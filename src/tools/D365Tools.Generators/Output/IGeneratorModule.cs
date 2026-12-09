// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Generators.I18n;
using D365Tools.Generators.Metadata;

namespace D365Tools.Generators.Output;

/// <summary>A generated file.</summary>
/// <param name="Path">The path relative to the configuration directory, with <c>/</c> separators.</param>
/// <param name="Content">The content with LF line endings, including the generated-file header.</param>
public sealed record GeneratedFile(string Path, string Content);

/// <summary>The validated inputs of all output modules of one configuration.</summary>
/// <param name="I18n">The translation model, if translations are configured.</param>
public sealed record GenerationModel(I18nModel? I18n)
{
    /// <summary>Gets the metadata snapshot, if early-bound generation is configured.</summary>
    public MetadataSnapshot? Metadata { get; init; }
}

/// <summary>
/// An output module turns the model into files below the directory it owns. Files in an owned directory that
/// carry the generated-file header but are no longer produced are deleted.
/// </summary>
public interface IGeneratorModule
{
    /// <summary>Gets the owned output directory, relative to the configuration directory.</summary>
    string OutputDirectory { get; }

    /// <summary>Generates the files.</summary>
    /// <param name="model">The model.</param>
    /// <returns>The files, each below <see cref="OutputDirectory"/>.</returns>
    IEnumerable<GeneratedFile> Generate(GenerationModel model);
}
