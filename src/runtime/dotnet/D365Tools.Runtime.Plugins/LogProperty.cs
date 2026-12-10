// SPDX-License-Identifier: MIT

using D365Tools.Runtime.Errors;

namespace D365Tools.Runtime.Plugins;

/// <summary>A named value of a structured log entry.</summary>
public sealed class LogProperty
{
    /// <summary>Creates a property.</summary>
    /// <param name="name">The name: ASCII letters and digits, written in camelCase.</param>
    /// <param name="value">The value; written with invariant formatting.</param>
    public LogProperty(string name, object? value)
    {
        Name = Guard.NotNullOrEmpty(name);
        Value = value;
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets the value.</summary>
    public object? Value { get; }
}
