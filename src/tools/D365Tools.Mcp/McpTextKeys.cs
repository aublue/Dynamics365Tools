// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp;

/// <summary>Keys of non-error texts of the MCP server. English texts in <c>i18n/en.json</c>.</summary>
public static class McpTextKeys
{
    /// <summary>Device code sign-in prompt, written to standard error. Placeholders: <c>{url}</c>, <c>{code}</c>.</summary>
    public static readonly TranslationKey DeviceCodePrompt = new("mcp.host.deviceCode");

    /// <summary>
    /// Confirmation dialog text of a write. Placeholders: <c>{operation}</c>, <c>{table}</c>, <c>{environment}</c>,
    /// <c>{profile}</c>, <c>{preview}</c> (the change set as JSON).
    /// </summary>
    public static readonly TranslationKey ConfirmWrite = new("mcp.write.confirmMessage");

    /// <summary>Reminder in the result of a customizing write that the change exists in Dev only.</summary>
    public static readonly TranslationKey CustomizingNextStep = new("mcp.customizing.nextStep");

    /// <summary>Label of the yes/no field of the confirmation dialog.</summary>
    public static readonly TranslationKey ConfirmField = new("mcp.write.confirmField");
}
