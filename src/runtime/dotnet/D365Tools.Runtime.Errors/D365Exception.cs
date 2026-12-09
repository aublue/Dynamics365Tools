// SPDX-License-Identifier: MIT

using System;
using System.Diagnostics.CodeAnalysis;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Errors;

/// <summary>
/// Throws a <see cref="D365Error"/>. <see cref="Exception.Message"/> is the error code only; the user-facing text
/// is produced with <see cref="ErrorMessageFormatter"/> at the boundary (for example the plug-in bridge).
/// </summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Errors are created from keys only; constructors taking a free-text message would bypass i18n.")]
public sealed class D365Exception : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="error">The error.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public D365Exception(D365Error error)
        : this(error, null)
    {
    }

    /// <summary>Creates the exception for a foreign error that was mapped to <paramref name="error"/>.</summary>
    /// <param name="error">The error.</param>
    /// <param name="innerException">The original exception; its details belong in logs only.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public D365Exception(D365Error error, Exception? innerException)
        : base(CodeOf(error), innerException)
    {
        Error = error;
    }

    /// <summary>Creates the exception from a key and placeholder values.</summary>
    /// <param name="key">The key.</param>
    /// <param name="arguments">The placeholder values.</param>
    public D365Exception(TranslationKey key, params TranslationArgument[] arguments)
        : this(new D365Error(key, arguments))
    {
    }

    /// <summary>Gets the error.</summary>
    public D365Error Error { get; }

    /// <summary>Gets the stable error code, which is the key value.</summary>
    public string ErrorCode => Error.ErrorCode;

    private static string CodeOf(D365Error error) =>
        (error ?? throw new ArgumentNullException(nameof(error))).ErrorCode;
}
