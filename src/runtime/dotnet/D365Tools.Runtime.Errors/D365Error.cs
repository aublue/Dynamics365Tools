// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Errors;

/// <summary>
/// An end-user error identified by its translation key, with typed placeholder values. Immutable. The key is
/// the stable error code; logs and telemetry store the key and arguments, never the translated text.
/// Programming errors (argument and invariant violations) use the standard .NET exceptions instead.
/// </summary>
public sealed class D365Error
{
    /// <summary>Creates an error.</summary>
    /// <param name="key">The key; it is also the error code.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is the default value.</exception>
    public D365Error(TranslationKey key, TranslationArguments arguments)
    {
        if (key.Value.Length == 0)
        {
            throw new ArgumentException("An error needs a key.", nameof(key));
        }

        Key = key;
        Arguments = arguments ?? throw new ArgumentNullException(nameof(arguments));
    }

    /// <summary>Creates an error with placeholder values.</summary>
    /// <param name="key">The key; it is also the error code.</param>
    /// <param name="arguments">The placeholder values. Names must be unique.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is the default value or a name is duplicated.</exception>
    public D365Error(TranslationKey key, params TranslationArgument[] arguments)
        : this(key, TranslationArguments.Create(arguments))
    {
    }

    /// <summary>Gets the translation key.</summary>
    public TranslationKey Key { get; }

    /// <summary>Gets the stable error code, which is the key value.</summary>
    public string ErrorCode => Key.Value;

    /// <summary>Gets the placeholder values.</summary>
    public TranslationArguments Arguments { get; }

    /// <summary>Returns the error code.</summary>
    /// <returns>The error code.</returns>
    public override string ToString() => ErrorCode;
}
