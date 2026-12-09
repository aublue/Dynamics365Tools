// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Errors;

/// <summary>
/// Produces the user-facing message of an error: the translated text followed by the error code in parentheses,
/// for example <c>Name is required. (validation.required)</c>. When no translation exists, the message is the
/// error code alone. Bridges such as the plug-in runtime pass this message to the platform exception.
/// </summary>
public static class ErrorMessageFormatter
{
    /// <summary>Formats in the current user's language (resolved only now).</summary>
    /// <param name="translator">The translator.</param>
    /// <param name="error">The error.</param>
    /// <returns>The message including the error code.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static string Format(ITranslator translator, D365Error error)
    {
        var checkedError = error ?? throw new ArgumentNullException(nameof(error));
        var text = (translator ?? throw new ArgumentNullException(nameof(translator)))
            .Translate(checkedError.Key, checkedError.Arguments);
        return Combine(text, checkedError.ErrorCode);
    }

    /// <summary>Formats in <paramref name="language"/>.</summary>
    /// <param name="translator">The translator.</param>
    /// <param name="language">The language tag; null or blank means the fallback language.</param>
    /// <param name="error">The error.</param>
    /// <returns>The message including the error code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="translator"/> or <paramref name="error"/> is null.</exception>
    public static string Format(ITranslator translator, string? language, D365Error error)
    {
        var checkedError = error ?? throw new ArgumentNullException(nameof(error));
        var text = (translator ?? throw new ArgumentNullException(nameof(translator)))
            .Translate(language, checkedError.Key, checkedError.Arguments);
        return Combine(text, checkedError.ErrorCode);
    }

    private static string Combine(string text, string errorCode) =>
        string.Equals(text, errorCode, StringComparison.Ordinal) ? errorCode : text + " (" + errorCode + ")";
}
