// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.Errors;

/// <summary>
/// Placeholder error key used to prove the build setup. Identifies an error by a dotted key.
/// </summary>
/// <param name="Value">The dotted key, for example <c>validation.required</c>.</param>
public readonly record struct ErrorKey(string Value)
{
    /// <summary>Returns the key value.</summary>
    /// <returns>The dotted key.</returns>
    public override string ToString() => Value;
}
