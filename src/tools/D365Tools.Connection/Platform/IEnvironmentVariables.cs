// SPDX-License-Identifier: AGPL-3.0-only

using System;

namespace D365Tools.Connection.Platform;

/// <summary>Reads environment variables; substituted in tests.</summary>
public interface IEnvironmentVariables
{
    /// <summary>Gets a variable.</summary>
    /// <param name="name">The variable name.</param>
    /// <returns>The value, or <see langword="null"/> when the variable is not set or empty.</returns>
    string? Read(string name);
}

/// <summary>The environment variables of the current process; empty values count as not set.</summary>
public sealed class ProcessEnvironmentVariables : IEnvironmentVariables
{
    private readonly Func<string, string?> _lookup;

    /// <summary>Reads the variables of the current process.</summary>
    public ProcessEnvironmentVariables()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    /// <summary>Reads variables through <paramref name="lookup"/>.</summary>
    /// <param name="lookup">Returns the raw value of a variable.</param>
    public ProcessEnvironmentVariables(Func<string, string?> lookup)
    {
        _lookup = lookup ?? throw new ArgumentNullException(nameof(lookup));
    }

    /// <inheritdoc/>
    public string? Read(string name)
    {
        var value = _lookup(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
