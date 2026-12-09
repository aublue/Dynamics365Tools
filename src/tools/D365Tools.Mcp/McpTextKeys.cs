// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp;

/// <summary>Keys of non-error texts of the MCP server. English texts in <c>i18n/en.json</c>.</summary>
public static class McpTextKeys
{
    /// <summary>Device code sign-in prompt, written to standard error. Placeholders: <c>{url}</c>, <c>{code}</c>.</summary>
    public static readonly TranslationKey DeviceCodePrompt = new("mcp.host.deviceCode");
}
