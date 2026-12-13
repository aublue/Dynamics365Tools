// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp;

/// <summary>
/// Error keys of the MCP server. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.
/// </summary>
public static class McpErrorKeys
{
    /// <summary>An unknown command-line option. Placeholder: <c>{option}</c>.</summary>
    public static readonly TranslationKey SettingUnknown = new("mcp.settings.unknownOption");

    /// <summary>An option needs a value. Placeholder: <c>{option}</c>.</summary>
    public static readonly TranslationKey SettingValueMissing = new("mcp.settings.valueMissing");

    /// <summary>An option has an invalid value. Placeholders: <c>{option}</c>, <c>{value}</c>.</summary>
    public static readonly TranslationKey SettingInvalid = new("mcp.settings.invalidValue");

    /// <summary>No connection profile was configured.</summary>
    public static readonly TranslationKey ProfileMissing = new("mcp.settings.profileMissing");

    /// <summary>The tool does not exist or is not enabled. Placeholder: <c>{tool}</c>.</summary>
    public static readonly TranslationKey ToolUnknown = new("mcp.tool.unknown");

    /// <summary>A required tool argument is missing. Placeholder: <c>{argument}</c>.</summary>
    public static readonly TranslationKey ArgumentMissing = new("mcp.tool.argumentMissing");

    /// <summary>A tool argument has the wrong type or value. Placeholder: <c>{argument}</c>.</summary>
    public static readonly TranslationKey ArgumentInvalid = new("mcp.tool.argumentInvalid");

    /// <summary>The table is blocked by the access policy. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey TableDenied = new("mcp.access.tableDenied");

    /// <summary>The column is blocked by the access policy. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ColumnDenied = new("mcp.access.columnDenied");

    /// <summary>A query names no columns.</summary>
    public static readonly TranslationKey ColumnsRequired = new("mcp.query.columnsRequired");

    /// <summary>A FetchXML query asks for all columns.</summary>
    public static readonly TranslationKey AllColumnsNotAllowed = new("mcp.query.allColumnsNotAllowed");

    /// <summary>The FetchXML is not well-formed or has no single root entity.</summary>
    public static readonly TranslationKey FetchXmlInvalid = new("mcp.query.fetchXmlInvalid");

    /// <summary>Both or neither of <c>fetchXml</c> and <c>table</c> were given.</summary>
    public static readonly TranslationKey QuerySourceAmbiguous = new("mcp.query.sourceAmbiguous");

    /// <summary>A filter operator is unknown. Placeholder: <c>{operator}</c>.</summary>
    public static readonly TranslationKey OperatorUnknown = new("mcp.query.operatorUnknown");

    /// <summary>The paging cursor cannot be read.</summary>
    public static readonly TranslationKey CursorInvalid = new("mcp.query.cursorInvalid");

    /// <summary>A filter operator does not fit the column type. Placeholders: <c>{operator}</c>, <c>{column}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey OperatorTypeMismatch = new("mcp.query.operatorTypeMismatch");

    /// <summary>A filter value does not fit the column type. Placeholders: <c>{column}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey ValueTypeMismatch = new("mcp.query.valueTypeMismatch");

    /// <summary>The table is not in the metadata. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey TableUnknown = new("mcp.metadata.tableUnknown");

    /// <summary>The table is not in the metadata; similar names exist. Placeholders: <c>{table}</c>, <c>{suggestions}</c>.</summary>
    public static readonly TranslationKey TableUnknownWithSuggestions = new("mcp.metadata.tableUnknownSuggest");

    /// <summary>The column is not in the metadata of the table. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ColumnUnknown = new("mcp.metadata.columnUnknown");

    /// <summary>
    /// The column is not in the metadata of the table; similar names exist. Placeholders: <c>{table}</c>,
    /// <c>{column}</c>, <c>{suggestions}</c>.
    /// </summary>
    public static readonly TranslationKey ColumnUnknownWithSuggestions = new("mcp.metadata.columnUnknownSuggest");

    /// <summary>The column has no choice values. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey NotAChoice = new("mcp.metadata.notChoice");

    /// <summary>The global choice does not exist. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey ChoiceSetUnknown = new("mcp.metadata.choiceSetUnknown");

    /// <summary>A metadata snapshot file is missing or invalid. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey MetadataSnapshotInvalid = new("mcp.metadata.snapshotInvalid");

    /// <summary>A resource does not exist or is blocked. Placeholder: <c>{uri}</c>.</summary>
    public static readonly TranslationKey ResourceUnknown = new("mcp.resource.unknown");

    /// <summary>Dataverse service protection limits were hit. Placeholder: <c>{seconds}</c>.</summary>
    public static readonly TranslationKey Throttled = new("mcp.dataverse.throttled");

    /// <summary>The record does not exist.</summary>
    public static readonly TranslationKey RecordNotFound = new("mcp.dataverse.notFound");

    /// <summary>The user lacks a privilege.</summary>
    public static readonly TranslationKey AccessDenied = new("mcp.dataverse.accessDenied");

    /// <summary>Dataverse rejected the request as invalid (unknown table, column or argument).</summary>
    public static readonly TranslationKey InvalidRequest = new("mcp.dataverse.invalidRequest");

    /// <summary>Any other Dataverse fault. Placeholder: <c>{code}</c> (hexadecimal fault code).</summary>
    public static readonly TranslationKey DataverseFailed = new("mcp.dataverse.failed");

    /// <summary>A write tool was called without write access (defense in depth; such tools are not registered).</summary>
    public static readonly TranslationKey WriteNotAllowed = new("mcp.write.notAllowed");

    /// <summary>The column cannot be set by this operation. Placeholders: <c>{table}</c>, <c>{column}</c>, <c>{operation}</c>.</summary>
    public static readonly TranslationKey ColumnReadOnly = new("mcp.write.columnReadOnly");

    /// <summary>Columns of this type cannot be written. Placeholders: <c>{column}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey ColumnTypeNotWritable = new("mcp.write.typeNotWritable");

    /// <summary>
    /// The table has no such one-to-many or many-to-many relationship. Placeholders: <c>{table}</c>,
    /// <c>{relationship}</c>, <c>{relatedTable}</c>.
    /// </summary>
    public static readonly TranslationKey RelationshipUnknown = new("mcp.write.relationshipUnknown");

    /// <summary>The user declined the change in the confirmation dialog.</summary>
    public static readonly TranslationKey WriteDeclined = new("mcp.write.declined");

    /// <summary>The write rate limit of the session is reached. Placeholder: <c>{seconds}</c>.</summary>
    public static readonly TranslationKey WriteRateLimited = new("mcp.write.rateLimited");

    /// <summary>The confirmation token is malformed, forged, or belongs to other arguments, another tool or another session.</summary>
    public static readonly TranslationKey ConfirmationInvalid = new("mcp.confirmation.invalid");

    /// <summary>The confirmation token has expired.</summary>
    public static readonly TranslationKey ConfirmationExpired = new("mcp.confirmation.expired");

    /// <summary>The confirmation token was already used.</summary>
    public static readonly TranslationKey ConfirmationUsed = new("mcp.confirmation.used");

    /// <summary>A required setting of the hosted server is not set. Placeholder: <c>{variable}</c>.</summary>
    public static readonly TranslationKey HttpSettingMissing = new("mcp.http.settingMissing");

    /// <summary>A setting of the hosted server has an invalid value. Placeholders: <c>{variable}</c>, <c>{value}</c>.</summary>
    public static readonly TranslationKey HttpSettingInvalid = new("mcp.http.settingInvalid");

    /// <summary>Neither a required app role nor a required scope is configured. Placeholders: <c>{role}</c>, <c>{scope}</c>.</summary>
    public static readonly TranslationKey HttpPermissionMissing = new("mcp.http.permissionMissing");

    /// <summary>Write access is enabled for the hosted server without a write role. Placeholder: <c>{variable}</c>.</summary>
    public static readonly TranslationKey HttpWriteRoleMissing = new("mcp.http.writeRoleMissing");

    /// <summary>A customizing write was called for a profile that is not Dev. Placeholder: <c>{type}</c>.</summary>
    public static readonly TranslationKey CustomizingDevOnly = new("mcp.customizing.devOnly");

    /// <summary>A customizing response exceeds the response budget. Placeholders: <c>{length}</c>, <c>{budget}</c>.</summary>
    public static readonly TranslationKey CustomizingResponseTooLarge = new("mcp.customizing.responseTooLarge");

    /// <summary>A label names a language that is not provisioned. Placeholders: <c>{language}</c>, <c>{languages}</c>.</summary>
    public static readonly TranslationKey CustomizingLanguageNotProvisioned = new("mcp.customizing.languageNotProvisioned");

    /// <summary>Raw XML and structured changes were mixed.</summary>
    public static readonly TranslationKey ViewSourceAmbiguous = new("mcp.customizing.view.sourceAmbiguous");

    /// <summary>The view cannot be customized. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey ViewNotCustomizable = new("mcp.customizing.view.notCustomizable");

    /// <summary>The operation needs a public view. Placeholders: <c>{view}</c>, <c>{queryType}</c>.</summary>
    public static readonly TranslationKey ViewNotPublic = new("mcp.customizing.view.notPublic");

    /// <summary>A managed view cannot be deleted. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey ViewManaged = new("mcp.customizing.view.managed");

    /// <summary>The default view cannot be deleted. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey ViewIsDefault = new("mcp.customizing.view.isDefault");

    /// <summary>A system-required view cannot be deleted. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey ViewSystemRequired = new("mcp.customizing.view.systemRequired");

    /// <summary>An inactive view cannot be the default. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey ViewInactive = new("mcp.customizing.view.inactive");

    /// <summary>The view belongs to another table. Placeholders: <c>{view}</c>, <c>{table}</c>.</summary>
    public static readonly TranslationKey ViewOtherTable = new("mcp.customizing.view.otherTable");

    /// <summary>The form cannot be customized. Placeholder: <c>{form}</c>.</summary>
    public static readonly TranslationKey FormNotCustomizable = new("mcp.customizing.form.notCustomizable");

    /// <summary>The form tools do not change forms of this type. Placeholders: <c>{form}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey FormTypeNotEditable = new("mcp.customizing.form.typeNotEditable");

    /// <summary>A subgrid view belongs to another table. Placeholders: <c>{view}</c>, <c>{table}</c>, <c>{subgrid}</c>.</summary>
    public static readonly TranslationKey FormViewOtherTable = new("mcp.customizing.form.viewOtherTable");

    /// <summary>Screenshots of production environments need an explicit option. Placeholders: <c>{profile}</c>, <c>{option}</c>.</summary>
    public static readonly TranslationKey ScreenshotProductionBlocked = new("mcp.screenshot.productionBlocked");

    /// <summary>Too many screenshots within a minute. Placeholder: <c>{seconds}</c>.</summary>
    public static readonly TranslationKey ScreenshotRateLimited = new("mcp.screenshot.rateLimited");

    /// <summary>Another language switches a user setting for the capture and is allowed on Dev only. Placeholder: <c>{profile}</c>.</summary>
    public static readonly TranslationKey ScreenshotLanguageDevOnly = new("mcp.screenshot.languageDevOnly");

    /// <summary>Saving needs a project root. Placeholder: <c>{option}</c>.</summary>
    public static readonly TranslationKey ScreenshotProjectRootMissing = new("mcp.screenshot.projectRootMissing");

    /// <summary>The screenshot folder leaves the project root or is not a plain folder. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ScreenshotPathInvalid = new("mcp.screenshot.pathInvalid");

    /// <summary>An unexpected error inside the server.</summary>
    public static readonly TranslationKey Unexpected = new("mcp.server.unexpected");
}
