// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using D365Tools.Runtime.Errors;

namespace D365Tools.Cli;

/// <summary>Accepts secret references only; a plain secret on the command line would end up in the profile file and in shell history.</summary>
internal static class SecretReferences
{
    private static readonly string[] _schemes = ["env:", "keyring:"];

    /// <summary>Checks a secret reference.</summary>
    /// <param name="reference">The value of <c>--secret-reference</c>, or <see langword="null"/>.</param>
    /// <returns>The reference, unchanged.</returns>
    /// <exception cref="D365Exception">The value is not <c>env:NAME</c> or <c>keyring:NAME</c>.</exception>
    public static string? Validate(string? reference)
    {
        if (reference is null || Array.Exists(_schemes, scheme => HasName(reference, scheme)))
        {
            return reference;
        }

        throw new D365Exception(CliKeys.UsageSecretReference);
    }

    private static bool HasName(string reference, string scheme) =>
        reference.Length > scheme.Length && reference.StartsWith(scheme, StringComparison.Ordinal);
}

/// <summary>Reads values that the parser guarantees to be present.</summary>
internal static class ParseResultExtensions
{
    /// <summary>Reads a required argument.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The parse result.</param>
    /// <param name="argument">The argument.</param>
    /// <returns>The value.</returns>
    public static T GetRequiredValue<T>(this ParseResult result, Argument<T> argument) => result.GetValue(argument)!;

    /// <summary>Reads a required option or an option with a default value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The parse result.</param>
    /// <param name="option">The option.</param>
    /// <returns>The value.</returns>
    public static T GetRequiredValue<T>(this ParseResult result, Option<T> option) => result.GetValue(option)!;
}
