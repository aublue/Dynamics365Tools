// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>A web resource of the webpack build.</summary>
/// <param name="Name">The web resource name, for example <c>spk_/js/main.js</c>; also its path below <c>WebResources/</c> in the solution.</param>
/// <param name="File">The built file, relative to the output folder.</param>
internal sealed record WebResourceOutput(string Name, string File);

/// <summary>
/// Reads <c>registration-summary.json</c>: either an array, or an object with a <c>webResources</c> array, of
/// <c>{ "name": "...", "file": "..." }</c> entries. This layout is an assumption until the web resource build is merged.
/// </summary>
internal static class WebResourceSummary
{
    /// <summary>Reads the summary.</summary>
    /// <param name="path">The summary file.</param>
    /// <returns>The web resources in file order.</returns>
    public static IReadOnlyList<WebResourceOutput> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new D365Exception(SolutionErrorKeys.SummaryMissing, new TranslationArgument("path", path));
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            return Entries(document.RootElement).Select(Parse).ToList();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw Invalid(path);
        }
    }

    private static JsonElement.ArrayEnumerator Entries(JsonElement root) =>
        (root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("webResources")).EnumerateArray();

    private static WebResourceOutput Parse(JsonElement entry)
    {
        var name = entry.GetProperty("name").GetString() ?? string.Empty;
        var file = entry.GetProperty("file").GetString() ?? string.Empty;
        if (!IsSafe(name) || !IsSafe(file))
        {
            throw new KeyNotFoundException(name);
        }

        return new WebResourceOutput(name, file);
    }

    private static bool IsSafe(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains('\\', StringComparison.Ordinal) && !path.Split('/').Contains("..");

    private static D365Exception Invalid(string path) => new(SolutionErrorKeys.SummaryInvalid, new TranslationArgument("path", path));
}
