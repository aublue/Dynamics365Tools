// SPDX-License-Identifier: MIT

using System;
using System.Runtime.CompilerServices;

namespace D365Tools.Runtime.Errors;

/// <summary>
/// Argument checks that work on every target framework. Replaces the <c>ArgumentNullException.ThrowIfNull</c>
/// family, which does not exist on .NET Framework.
/// </summary>
public static class Guard
{
    /// <summary>Returns <paramref name="value"/> or throws when it is null.</summary>
    /// <typeparam name="T">The reference type of the argument.</typeparam>
    /// <param name="value">The argument to check.</param>
    /// <param name="paramName">The argument expression, filled in by the compiler.</param>
    /// <returns>The non-null argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static T NotNull<T>(T? value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where T : class
    {
        return value ?? throw new ArgumentNullException(paramName);
    }

    /// <summary>Returns <paramref name="value"/> or throws when it is null or empty.</summary>
    /// <param name="value">The argument to check.</param>
    /// <param name="paramName">The argument expression, filled in by the compiler.</param>
    /// <returns>The non-empty argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty.</exception>
    public static string NotNullOrEmpty(string? value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        var checkedValue = NotNull(value, paramName);
        if (checkedValue.Length == 0)
        {
            throw new ArgumentException("The value cannot be empty.", paramName);
        }

        return checkedValue;
    }
}
