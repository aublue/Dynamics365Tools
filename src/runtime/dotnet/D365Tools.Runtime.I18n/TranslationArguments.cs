// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;

namespace D365Tools.Runtime.I18n;

/// <summary>An immutable, ordered set of placeholder values with unique names.</summary>
public sealed class TranslationArguments : IReadOnlyList<TranslationArgument>
{
    private readonly TranslationArgument[] _items;

    private TranslationArguments(TranslationArgument[] items)
    {
        _items = items;
    }

    /// <summary>Gets the empty argument set.</summary>
    public static TranslationArguments Empty { get; } = new(Array.Empty<TranslationArgument>());

    /// <inheritdoc/>
    public int Count => _items.Length;

    /// <inheritdoc/>
    public TranslationArgument this[int index] => _items[index];

    /// <summary>Creates an argument set from a copy of <paramref name="arguments"/>.</summary>
    /// <param name="arguments">The arguments. Names must be unique.</param>
    /// <returns>The argument set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is null.</exception>
    /// <exception cref="ArgumentException">A name occurs more than once or an argument is the default value.</exception>
    public static TranslationArguments Create(params TranslationArgument[] arguments)
    {
        var items = (TranslationArgument[])(arguments ?? throw new ArgumentNullException(nameof(arguments))).Clone();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item.Name is null || !names.Add(item.Name))
            {
                throw new ArgumentException("Placeholder names must be set and unique.", nameof(arguments));
            }
        }

        return items.Length == 0 ? Empty : new TranslationArguments(items);
    }

    /// <summary>Returns a new set with <paramref name="name"/> added.</summary>
    /// <param name="name">The placeholder name.</param>
    /// <param name="value">The value.</param>
    /// <returns>A new argument set; this instance is unchanged.</returns>
    /// <exception cref="ArgumentException">The name is invalid or already present.</exception>
    public TranslationArguments With(string name, object? value)
    {
        var items = new TranslationArgument[_items.Length + 1];
        _items.CopyTo(items, 0);
        items[_items.Length] = new TranslationArgument(name, value);
        return Create(items);
    }

    /// <summary>Looks up a value by placeholder name (ordinal, case-sensitive).</summary>
    /// <param name="name">The placeholder name.</param>
    /// <param name="value">The value when found.</param>
    /// <returns><see langword="true"/> when the name is present.</returns>
    public bool TryGetValue(string name, out object? value)
    {
        foreach (var item in _items)
        {
            if (string.Equals(item.Name, name, StringComparison.Ordinal))
            {
                value = item.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <inheritdoc/>
    public IEnumerator<TranslationArgument> GetEnumerator() => ((IEnumerable<TranslationArgument>)_items).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
