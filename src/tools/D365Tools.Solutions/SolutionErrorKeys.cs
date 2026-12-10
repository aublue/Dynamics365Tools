// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>
/// Error keys of the solution tools. The English texts live in the <c>i18n/en.json</c> of <c>dvt</c>; a test keeps both in sync.
/// </summary>
public static class SolutionErrorKeys
{
    /// <summary>The solution folder does not exist. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey FolderNotFound = new("solution.folder.notFound");

    /// <summary>A file does not exist. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey FileNotFound = new("solution.file.notFound");

    /// <summary>An XML file is not UTF-8. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey EncodingUnsupported = new("solution.xml.encodingUnsupported");

    /// <summary>An XML file is not well-formed. Placeholders: <c>{path}</c>, <c>{reason}</c>.</summary>
    public static readonly TranslationKey XmlInvalid = new("solution.xml.invalid");

    /// <summary>A version is not four numbers. Placeholder: <c>{value}</c>.</summary>
    public static readonly TranslationKey VersionInvalid = new("solution.version.invalid");

    /// <summary>The solution manifest is missing. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ManifestNotFound = new("solution.manifest.notFound");

    /// <summary>The manifest has no version element. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ManifestVersionMissing = new("solution.manifest.versionMissing");

    /// <summary>A plug-in assembly option is not name=path. Placeholder: <c>{value}</c>.</summary>
    public static readonly TranslationKey PluginSpecInvalid = new("solution.mapping.pluginSpecInvalid");

    /// <summary>The solution folder has no plug-in assembly of that name. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey PluginNotFound = new("solution.mapping.pluginNotFound");

    /// <summary>The solution folder has several plug-in assemblies of that name. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey PluginAmbiguous = new("solution.mapping.pluginAmbiguous");

    /// <summary>The web resource is not part of the solution folder. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey WebResourceNotInSolution = new("solution.mapping.webResourceNotInSolution");

    /// <summary>The registration summary is missing. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey SummaryMissing = new("solution.mapping.summaryMissing");

    /// <summary>The registration summary is not valid. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey SummaryInvalid = new("solution.mapping.summaryInvalid");

    /// <summary>The registration summary has an unsupported version. Placeholders: <c>{path}</c>, <c>{version}</c>.</summary>
    public static readonly TranslationKey SummaryVersionUnsupported = new("solution.mapping.summaryVersionUnsupported");

    /// <summary>A web resource occurs twice. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey DuplicateWebResource = new("solution.mapping.duplicateWebResource");

    /// <summary>A zip file is not a valid archive. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ZipInvalid = new("solution.zip.invalid");
}
