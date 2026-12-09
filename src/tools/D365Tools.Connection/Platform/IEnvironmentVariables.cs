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

/// <summary>The environment variables of the current process.</summary>
public sealed class ProcessEnvironmentVariables : IEnvironmentVariables
{
    /// <inheritdoc/>
    public string? Read(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
