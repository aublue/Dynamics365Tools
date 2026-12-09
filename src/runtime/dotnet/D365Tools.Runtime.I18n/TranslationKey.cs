// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Identifies a translatable text by its dot-separated key, for example <c>validation.required</c>.
/// Generated key constants are of this type, so code never passes keys as plain strings.
/// </summary>
public readonly struct TranslationKey : IEquatable<TranslationKey>
{
    /// <summary>Prefix of keys that form a stable, public contract (for example for the Translate custom API).</summary>
    public const string PublicPrefix = "public.";

    private readonly string? _value;

    /// <summary>Creates a key.</summary>
    /// <param name="value">The dot-separated key. Segments must not be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty or has an empty segment.</exception>
    public TranslationKey(string value)
    {
        _value = value ?? throw new ArgumentNullException(nameof(value));
        if (!HasValidSegments(value))
        {
            throw new ArgumentException("A translation key needs non-empty, dot-separated segments.", nameof(value));
        }
    }

    /// <summary>Gets the dot-separated key. Empty for the default value.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Gets a value indicating whether the key is part of the stable public contract.</summary>
    public bool IsPublic => Value.StartsWith(PublicPrefix, StringComparison.Ordinal);

    /// <summary>Compares two keys by value.</summary>
    /// <param name="left">The first key.</param>
    /// <param name="right">The second key.</param>
    /// <returns><see langword="true"/> when both keys have the same value.</returns>
    public static bool operator ==(TranslationKey left, TranslationKey right) => left.Equals(right);

    /// <summary>Compares two keys by value.</summary>
    /// <param name="left">The first key.</param>
    /// <param name="right">The second key.</param>
    /// <returns><see langword="true"/> when the keys differ.</returns>
    public static bool operator !=(TranslationKey left, TranslationKey right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(TranslationKey other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TranslationKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <summary>Returns the key value.</summary>
    /// <returns>The dot-separated key.</returns>
    public override string ToString() => Value;

    private static bool HasValidSegments(string value) =>
        Array.TrueForAll(value.Split('.'), segment => segment.Length > 0);
}
