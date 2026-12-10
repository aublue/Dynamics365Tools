// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;

namespace D365Tools.Scaffolding;

/// <summary>Loads the embedded templates and fills in their <c>%%Name%%</c> tokens.</summary>
internal static class Templates
{
    private const string Prefix = "D365Tools.Scaffolding.Templates.";

    /// <summary>Renders a template.</summary>
    /// <param name="name">The template file name, for example <c>plugin.cs.tpl</c>.</param>
    /// <param name="tokens">The token values by name.</param>
    /// <returns>The text.</returns>
    public static string Render(string name, IReadOnlyDictionary<string, string> tokens)
    {
        using var stream = typeof(Templates).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new InvalidOperationException();
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        foreach (var (key, value) in tokens)
        {
            text = text.Replace("%%" + key + "%%", value, StringComparison.Ordinal);
        }

        return text;
    }
}
