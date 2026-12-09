// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace D365Tools.Mcp.Formatting;

/// <summary>The one JSON text form of responses, used both for measuring and for sending.</summary>
internal static class McpJson
{
    /// <summary>
    /// Compact, and non-ASCII letters stay unescaped (fewer characters). The text is a JSON payload inside a JSON-RPC
    /// message and never embedded in HTML, so the relaxed encoder is safe here.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    /// <summary>Serializes a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The JSON text.</returns>
    public static string Text(JsonNode node) => node.ToJsonString(Options);
}
