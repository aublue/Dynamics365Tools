// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// Every text of the unified validation in every language. The texts of the built-in rules are the same as in
/// <c>validationMessages</c> of <c>@d365tools/validation</c>; the shared test vectors check both sides.
/// </summary>
/// <remarks>
/// TODO: hand-written because no runtime i18n resource files exist yet. Switch to the generated catalog once the
/// texts live in resource files.
/// </remarks>
public static class ValidationTextCatalog
{
    /// <summary>Gets the catalog with every text in every language.</summary>
    public static ITranslationCatalog Instance { get; } = new InMemoryTranslationCatalog(CreateEntries());

    /// <summary>
    /// Returns a catalog that looks a text up in <paramref name="projectCatalog"/> first and then in this catalog.
    /// Register it as the plug-in's <see cref="ITranslationCatalog"/>, so the messages of custom rule keys (from the
    /// project's generated catalog) and of the built-in rules are both translated.
    /// </summary>
    /// <param name="projectCatalog">The project's generated catalog.</param>
    /// <returns>The combined catalog.</returns>
    public static ITranslationCatalog Including(ITranslationCatalog projectCatalog)
    {
        return new CombinedCatalog(Guard.NotNull(projectCatalog), Instance);
    }

    private static TranslationEntry[] CreateEntries()
    {
        return new[]
        {
            new TranslationEntry("en", ValidationTextKeys.Validation.Required, "Enter a value."),
            new TranslationEntry("de", ValidationTextKeys.Validation.Required, "Geben Sie einen Wert ein."),
            new TranslationEntry("en", ValidationTextKeys.Validation.MaxLength, "Enter at most {max} characters."),
            new TranslationEntry("de", ValidationTextKeys.Validation.MaxLength, "Geben Sie höchstens {max} Zeichen ein."),
            new TranslationEntry("en", ValidationTextKeys.Validation.Range, "Enter a value from {min} to {max}."),
            new TranslationEntry("de", ValidationTextKeys.Validation.Range, "Geben Sie einen Wert von {min} bis {max} ein."),
            new TranslationEntry("en", ValidationTextKeys.Validation.Min, "Enter a value of at least {min}."),
            new TranslationEntry("de", ValidationTextKeys.Validation.Min, "Geben Sie einen Wert von mindestens {min} ein."),
            new TranslationEntry("en", ValidationTextKeys.Validation.Max, "Enter a value of at most {max}."),
            new TranslationEntry("de", ValidationTextKeys.Validation.Max, "Geben Sie einen Wert von höchstens {max} ein."),
            new TranslationEntry("en", ValidationTextKeys.Validation.Pattern, "The value does not have the expected format."),
            new TranslationEntry("de", ValidationTextKeys.Validation.Pattern, "Der Wert hat nicht das erwartete Format."),
            new TranslationEntry("en", ValidationTextKeys.Validation.UnknownTable, "No validation rules exist for the table {table}. Contact your administrator."),
            new TranslationEntry("de", ValidationTextKeys.Validation.UnknownTable, "Für die Tabelle {table} gibt es keine Validierungsregeln. Wenden Sie sich an Ihren Administrator."),
            new TranslationEntry("en", ValidationTextKeys.Validation.ScriptFailed, "The validation rules could not be run. Contact your administrator."),
            new TranslationEntry("de", ValidationTextKeys.Validation.ScriptFailed, "Die Validierungsregeln konnten nicht ausgeführt werden. Wenden Sie sich an Ihren Administrator."),
        };
    }

    private sealed class CombinedCatalog(ITranslationCatalog first, ITranslationCatalog second) : ITranslationCatalog
    {
        public bool TryGetTemplate(string language, TranslationKey key, [NotNullWhen(true)] out string? text)
        {
            return first.TryGetTemplate(language, key, out text) || second.TryGetTemplate(language, key, out text);
        }
    }
}
