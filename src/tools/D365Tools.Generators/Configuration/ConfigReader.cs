// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Text.Json;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.Configuration;

/// <summary>Reads and validates <c>d365tools.config.json</c>.</summary>
public sealed class ConfigReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the reader.</summary>
    /// <param name="fileSystem">The file system.</param>
    public ConfigReader(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Reads a configuration file.</summary>
    /// <param name="path">The absolute path of the file.</param>
    /// <param name="diagnostics">Receives the problems found.</param>
    /// <returns>The configuration, or <see langword="null"/> when it cannot be used.</returns>
    public GeneratorConfig? Read(string path, ICollection<Diagnostic> diagnostics)
    {
        var file = System.IO.Path.GetFileName(path);
        if (!_fileSystem.FileExists(path))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.ConfigNotFound, $"The configuration file {path} does not exist."));
            return null;
        }

        var config = Deserialize(_fileSystem.ReadAllText(path), file, diagnostics);
        if (config is null)
        {
            return null;
        }

        var problems = ConfigValidator.Validate(config, System.IO.Path.GetDirectoryName(path)!);
        foreach (var problem in problems)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.ConfigInvalid, problem, file));
        }

        return problems.Count == 0 ? config : null;
    }

    private static GeneratorConfig? Deserialize(string json, string file, ICollection<Diagnostic> diagnostics)
    {
        try
        {
            return JsonSerializer.Deserialize<GeneratorConfig>(json, Options)
                ?? throw new JsonException("The configuration must be a JSON object.");
        }
        catch (JsonException exception)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.ConfigInvalid, exception.Message, file));
            return null;
        }
    }
}
