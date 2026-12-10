// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>
/// Error keys of the scaffolding commands. The English texts live in <c>i18n/en.json</c> of this project; a test in
/// the CLI keeps both in sync.
/// </summary>
public static class ScaffoldErrorKeys
{
    /// <summary>No <c>d365tools.config.json</c> was found. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey RootNotFound = new("scaffold.root.notFound");

    /// <summary>The configuration file is not valid JSON. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ConfigInvalid = new("scaffold.config.invalid");

    /// <summary>A section of the configuration that the command needs is missing. Placeholder: <c>{section}</c>.</summary>
    public static readonly TranslationKey ConfigSectionMissing = new("scaffold.config.sectionMissing");

    /// <summary>A file to create exists already. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey FileExists = new("scaffold.file.exists");

    /// <summary>A name is not PascalCase. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey NameNotPascalCase = new("scaffold.name.notPascalCase");

    /// <summary>A name is not a table logical name. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey NameNotLogicalName = new("scaffold.name.notLogicalName");

    /// <summary>A custom API name has no publisher prefix. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey NameNotCustomApi = new("scaffold.name.notCustomApi");

    /// <summary>The table is not part of the early-bound configuration. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey TableNotConfigured = new("scaffold.table.notConfigured");

    /// <summary>The snapshot file of a table is missing or invalid. Placeholders: <c>{table}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey TableSnapshotInvalid = new("scaffold.table.snapshotInvalid");

    /// <summary>The custom API is not part of the early-bound configuration. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey CustomApiNotConfigured = new("scaffold.customApi.notConfigured");

    /// <summary>The custom API is not in the snapshot. Placeholders: <c>{name}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey CustomApiNotInSnapshot = new("scaffold.customApi.notInSnapshot");

    /// <summary>The message is not supported by the plug-in scaffold. Placeholders: <c>{message}</c>, <c>{supported}</c>.</summary>
    public static readonly TranslationKey PluginMessageUnsupported = new("scaffold.plugin.messageUnsupported");

    /// <summary>The stage is not one of the supported stages. Placeholders: <c>{stage}</c>, <c>{supported}</c>.</summary>
    public static readonly TranslationKey PluginStageUnsupported = new("scaffold.plugin.stageUnsupported");

    /// <summary>The mode is not supported. Placeholders: <c>{mode}</c>, <c>{supported}</c>.</summary>
    public static readonly TranslationKey PluginModeUnsupported = new("scaffold.plugin.modeUnsupported");

    /// <summary>An asynchronous step must run in the PostOperation stage.</summary>
    public static readonly TranslationKey PluginAsyncStage = new("scaffold.plugin.asyncStage");

    /// <summary>The early-bound form type has not been generated. Placeholders: <c>{form}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey FormNotGenerated = new("scaffold.form.notGenerated");

    /// <summary>The form entry has no marker comment. Placeholders: <c>{path}</c>, <c>{marker}</c>.</summary>
    public static readonly TranslationKey FormEntryMarkerMissing = new("scaffold.form.entryMarkerMissing");

    /// <summary>The script is registered in the form entry already. Placeholders: <c>{script}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey FormScriptRegistered = new("scaffold.form.scriptRegistered");

    /// <summary>A translation key is not valid. Placeholders: <c>{key}</c>, <c>{reason}</c>.</summary>
    public static readonly TranslationKey I18nKeyInvalid = new("scaffold.i18n.keyInvalid");

    /// <summary>The translation key exists already. Placeholders: <c>{key}</c>, <c>{language}</c>.</summary>
    public static readonly TranslationKey I18nKeyExists = new("scaffold.i18n.keyExists");

    /// <summary>The key is a text and a group of keys at once. Placeholders: <c>{key}</c>, <c>{language}</c>.</summary>
    public static readonly TranslationKey I18nKeyConflict = new("scaffold.i18n.keyConflict");

    /// <summary>The text of a configured language is missing. Placeholder: <c>{language}</c>.</summary>
    public static readonly TranslationKey I18nTextMissing = new("scaffold.i18n.textMissing");

    /// <summary>A text was given for a language that is not configured. Placeholders: <c>{language}</c>, <c>{languages}</c>.</summary>
    public static readonly TranslationKey I18nLanguageUnknown = new("scaffold.i18n.languageUnknown");

    /// <summary>A text uses other placeholders than the default language. Placeholders: <c>{language}</c>, <c>{expected}</c>, <c>{actual}</c>.</summary>
    public static readonly TranslationKey I18nPlaceholderMismatch = new("scaffold.i18n.placeholderMismatch");

    /// <summary>A translation file is missing or is not a JSON object. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey I18nFileInvalid = new("scaffold.i18n.fileInvalid");
}
