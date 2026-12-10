// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace D365Tools.Registration;

/// <summary>
/// The file form of the manifest: indented JSON with two spaces, LF line ends, a final line end, camelCase names,
/// no null properties. Equal manifests always give byte-equal files.
/// </summary>
public static class ManifestJson
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Serializes a manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The file content.</returns>
    public static string Serialize(PluginManifest manifest) => JsonSerializer.Serialize(manifest, _options) + "\n";

    /// <summary>Reads a manifest file content.</summary>
    /// <param name="text">The file content.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="JsonException">The text is not a manifest.</exception>
    public static PluginManifest Deserialize(string text) =>
        JsonSerializer.Deserialize<PluginManifest>(text, _options) ?? throw new JsonException("The manifest is empty.");

    /// <summary>True when a committed file has the same content as a generated one; line ends are ignored.</summary>
    /// <param name="committed">The committed file content.</param>
    /// <param name="generated">The generated content.</param>
    /// <returns>Whether they are equal.</returns>
    public static bool AreEqual(string committed, string generated) =>
        string.Equals(committed.Replace("\r\n", "\n", StringComparison.Ordinal), generated, StringComparison.Ordinal);
}
