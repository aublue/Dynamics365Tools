// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Generators.Diagnostics;

/// <summary>Stable keys of all generator diagnostics. They are part of the tool's output contract.</summary>
public static class DiagnosticCodes
{
    /// <summary>The configuration file is not valid JSON or does not match the schema.</summary>
    public const string ConfigInvalid = "generator.config.invalid";

    /// <summary>A configuration file given on the command line does not exist.</summary>
    public const string ConfigNotFound = "generator.config.notFound";

    /// <summary>Two output modules would write the same file.</summary>
    public const string OutputPathConflict = "generator.output.pathConflict";

    /// <summary>The resource file of a configured language does not exist.</summary>
    public const string I18nFileMissing = "generator.i18n.fileMissing";

    /// <summary>A resource file is not valid JSON or its root is not an object.</summary>
    public const string I18nInvalidJson = "generator.i18n.invalidJson";

    /// <summary>A value in a resource file is neither an object nor a string.</summary>
    public const string I18nInvalidValue = "generator.i18n.invalidValue";

    /// <summary>A key has too few segments or a segment that is not allowed.</summary>
    public const string I18nInvalidKey = "generator.i18n.invalidKey";

    /// <summary>A key occurs more than once in one language after flattening.</summary>
    public const string I18nDuplicateKey = "generator.i18n.duplicateKey";

    /// <summary>A key is a text and a group of keys at the same time.</summary>
    public const string I18nKeyConflict = "generator.i18n.keyConflict";

    /// <summary>A key exists in some languages but not in all.</summary>
    public const string I18nMissingTranslation = "generator.i18n.missingTranslation";

    /// <summary>The placeholders of a key differ between languages.</summary>
    public const string I18nPlaceholderMismatch = "generator.i18n.placeholderMismatch";

    /// <summary>A non-public key is not referenced by any configured reference file.</summary>
    public const string I18nUnusedKey = "generator.i18n.unusedKey";

    /// <summary>The metadata snapshot has no file for a configured table.</summary>
    public const string MetadataFileMissing = "generator.metadata.fileMissing";

    /// <summary>A snapshot file is not valid JSON or does not match the snapshot schema.</summary>
    public const string MetadataInvalidJson = "generator.metadata.invalidJson";

    /// <summary>A snapshot file has a format version this generator does not read.</summary>
    public const string MetadataUnsupportedVersion = "generator.metadata.unsupportedVersion";

    /// <summary>A snapshot file contradicts itself or its file name.</summary>
    public const string MetadataInvalid = "generator.metadata.invalid";

    /// <summary>A name in the snapshot cannot be used as an identifier.</summary>
    public const string MetadataInvalidName = "generator.metadata.invalidName";

    /// <summary>A name or option value occurs more than once.</summary>
    public const string MetadataDuplicate = "generator.metadata.duplicate";

    /// <summary>The snapshot or the configuration refers to something the snapshot does not contain.</summary>
    public const string MetadataUnknownReference = "generator.metadata.unknownReference";

    /// <summary>An attribute, key or option set lacks details its type needs.</summary>
    public const string MetadataInvalidAttribute = "generator.metadata.invalidAttribute";
}
