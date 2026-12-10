// SPDX-License-Identifier: MIT

using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Validation;

/// <summary>One failed rule: the message key, its placeholder values and the column it belongs to.</summary>
public sealed class ValidationFailure
{
    /// <summary>The placeholder that carries the column of a failure in its error, unless the rule set it.</summary>
    public const string FieldArgument = "field";

    /// <summary>Creates a failure.</summary>
    /// <param name="key">The message key.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <param name="field">The logical name of the column, or null.</param>
    public ValidationFailure(TranslationKey key, TranslationArguments arguments, string? field)
    {
        Key = key;
        Arguments = Guard.NotNull(arguments);
        Field = field;
    }

    /// <summary>Gets the message key.</summary>
    public TranslationKey Key { get; }

    /// <summary>Gets the placeholder values.</summary>
    public TranslationArguments Arguments { get; }

    /// <summary>Gets the logical name of the column, or null when the failure concerns the whole record.</summary>
    public string? Field { get; }

    /// <summary>
    /// Returns the keyed error of the failure. The column is added as the placeholder <c>field</c> (unless the rule
    /// already set one), so logs and telemetry show it next to the key.
    /// </summary>
    /// <returns>The error.</returns>
    public D365Error ToError()
    {
        var arguments = Field is null || Arguments.TryGetValue(FieldArgument, out _)
            ? Arguments
            : Arguments.With(FieldArgument, Field);
        return new D365Error(Key, arguments);
    }
}
