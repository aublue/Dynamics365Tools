// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Text.Json;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.I18n;

/// <summary>
/// Reads a hierarchical i18n resource file: nested objects form the key, string values are the texts. Property
/// names are joined with <c>.</c> as written, so a property name may itself contain dots.
/// </summary>
public sealed class ResourceFileReader
{
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates the reader.</summary>
    /// <param name="fileSystem">The file system.</param>
    public ResourceFileReader(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Reads <c>&lt;source&gt;/&lt;language&gt;.json</c>.</summary>
    /// <param name="root">The configuration directory.</param>
    /// <param name="source">The resource directory relative to <paramref name="root"/>.</param>
    /// <param name="language">The language.</param>
    /// <param name="diagnostics">Receives the problems found.</param>
    /// <returns>The resource, or <see langword="null"/> when the file is missing or not valid JSON.</returns>
    public LanguageResource? Read(string root, string source, string language, ICollection<Diagnostic> diagnostics)
    {
        var path = RelativePath.Resolve(root, System.IO.Path.Combine(source, language + ".json"));
        var file = RelativePath.From(root, path);
        if (!_fileSystem.FileExists(path))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.I18nFileMissing, $"The resource file for language \"{language}\" does not exist.", file));
            return null;
        }

        var texts = new List<ResourceText>();
        try
        {
            using var document = JsonDocument.Parse(_fileSystem.ReadAllText(path).TrimStart('\uFEFF'));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("The root of a resource file must be an object.");
            }

            Flatten(document.RootElement, prefix: string.Empty, texts, file, diagnostics);
        }
        catch (JsonException exception)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.I18nInvalidJson, exception.Message, file));
            return null;
        }

        return new LanguageResource(language, file, texts);
    }

    private static void Flatten(
        JsonElement element, string prefix, List<ResourceText> texts, string file, ICollection<Diagnostic> diagnostics)
    {
        foreach (var property in element.EnumerateObject())
        {
            var key = prefix + property.Name;
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    Flatten(property.Value, key + ".", texts, file, diagnostics);
                    break;
                case JsonValueKind.String:
                    texts.Add(new ResourceText(key, property.Value.GetString()!));
                    break;
                default:
                    diagnostics.Add(new Diagnostic(
                        DiagnosticCodes.I18nInvalidValue,
                        $"Key \"{key}\" has a value of type {TypeName(property.Value.ValueKind)}; only texts (strings) and nested objects are allowed.",
                        file));
                    break;
            }
        }
    }

    private static string TypeName(JsonValueKind kind) => kind switch
    {
        JsonValueKind.True or JsonValueKind.False => "boolean",
        _ => kind.ToString().ToLowerInvariant(),
    };
}
