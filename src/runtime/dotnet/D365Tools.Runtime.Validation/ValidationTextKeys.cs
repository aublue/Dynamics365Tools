// SPDX-License-Identifier: MIT

using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// Translation keys of the unified validation, in the shape the i18n generator emits. The keys of the built-in
/// rules match <c>ValidationKeys</c> of <c>@d365tools/validation</c>; the texts are in
/// <see cref="ValidationTextCatalog"/>.
/// </summary>
/// <remarks>
/// TODO: hand-written because the runtime has no i18n resource files yet. Replace with generated keys and catalog
/// once the runtime texts move into resource files that the generator reads for both languages.
/// </remarks>
public static class ValidationTextKeys
{
    /// <summary>Keys below <c>validation</c>.</summary>
    public static class Validation
    {
        /// <summary>A value is missing.</summary>
        public static readonly TranslationKey Required = new TranslationKey("validation.required");

        /// <summary>A text is longer than {max} characters.</summary>
        public static readonly TranslationKey MaxLength = new TranslationKey("validation.maxLength");

        /// <summary>A number is outside {min} to {max}.</summary>
        public static readonly TranslationKey Range = new TranslationKey("validation.range");

        /// <summary>A number is below {min}.</summary>
        public static readonly TranslationKey Min = new TranslationKey("validation.min");

        /// <summary>A number is above {max}.</summary>
        public static readonly TranslationKey Max = new TranslationKey("validation.max");

        /// <summary>A text does not have the expected format.</summary>
        public static readonly TranslationKey Pattern = new TranslationKey("validation.pattern");

        /// <summary>The rules bundle has no rules for the table {table}.</summary>
        public static readonly TranslationKey UnknownTable = new TranslationKey("validation.unknownTable");

        /// <summary>The rules bundle could not be run (broken bundle, limit exceeded, error in a rule).</summary>
        public static readonly TranslationKey ScriptFailed = new TranslationKey("validation.scriptFailed");
    }
}
