// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.I18n;

/// <summary>A named placeholder value. The value keeps its type and is formatted only when a text is produced.</summary>
public readonly struct TranslationArgument
{
    /// <summary>Creates an argument.</summary>
    /// <param name="name">The placeholder name without braces, for example <c>count</c>.</param>
    /// <param name="value">The value, or null for an empty replacement.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid placeholder name.</exception>
    public TranslationArgument(string name, object? value)
    {
        if (!PlaceholderName.IsValid(name))
        {
            throw new ArgumentException("A placeholder name consists of ASCII letters, digits and underscores.", nameof(name));
        }

        Name = name;
        Value = value;
    }

    /// <summary>Gets the placeholder name.</summary>
    public string Name { get; }

    /// <summary>Gets the value.</summary>
    public object? Value { get; }
}
