// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>
/// Reads <c>registration-summary.json</c> of the web resource build: <c>{ "version": 1, "forms": [ { "webResourceName": "..." } ] }</c>.
/// Only version 1 is supported. The built file of a web resource has the web resource name as its path below the output folder.
/// </summary>
internal static class WebResourceSummary
{
    /// <summary>Reads the summary.</summary>
    /// <param name="path">The summary file.</param>
    /// <returns>The web resource names in file order.</returns>
    public static IReadOnlyList<string> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new D365Exception(SolutionErrorKeys.SummaryMissing, new TranslationArgument("path", path));
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            if (root.GetProperty("version").GetInt32() != 1)
            {
                throw new D365Exception(
                    SolutionErrorKeys.SummaryVersionUnsupported,
                    new TranslationArgument("path", path),
                    new TranslationArgument("version", root.GetProperty("version").GetRawText()));
            }

            return root.GetProperty("forms").EnumerateArray().Select(Parse).ToList();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw Invalid(path);
        }
    }

    private static string Parse(JsonElement entry)
    {
        var name = entry.GetProperty("webResourceName").GetString() ?? string.Empty;
        return IsSafe(name) ? name : throw new KeyNotFoundException(name);
    }

    private static bool IsSafe(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains('\\', StringComparison.Ordinal) && !path.Split('/').Contains("..");

    private static D365Exception Invalid(string path) => new(SolutionErrorKeys.SummaryInvalid, new TranslationArgument("path", path));
}
