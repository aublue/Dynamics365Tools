// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// Limits every engine runs with. They protect the plug-in from rules that loop, recurse or allocate without
/// bound. Exceeding a limit fails the validation with <c>validation.scriptFailed</c>.
/// </summary>
public sealed class ValidationLimits
{
    /// <summary>Creates limits.</summary>
    /// <param name="timeout">Longest run time of one validation.</param>
    /// <param name="maxStatements">Most statements one validation may execute.</param>
    /// <param name="maxRecursionDepth">Deepest call nesting.</param>
    /// <param name="maxMemoryBytes">Most memory one validation may allocate (approximate, per thread).</param>
    /// <param name="regexTimeout">Longest run time of one regular expression match.</param>
    /// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative.</exception>
    public ValidationLimits(TimeSpan timeout, int maxStatements, int maxRecursionDepth, long maxMemoryBytes, TimeSpan regexTimeout)
    {
        Timeout = Positive(timeout, nameof(timeout));
        MaxStatements = Positive(maxStatements, nameof(maxStatements));
        MaxRecursionDepth = Positive(maxRecursionDepth, nameof(maxRecursionDepth));
        MaxMemoryBytes = Positive(maxMemoryBytes, nameof(maxMemoryBytes));
        RegexTimeout = Positive(regexTimeout, nameof(regexTimeout));
    }

    /// <summary>Gets the default limits: 2 s, 1,000,000 statements, depth 64, 32 MB, 250 ms per regular expression.</summary>
    public static ValidationLimits Default { get; } =
        new ValidationLimits(TimeSpan.FromSeconds(2), 1_000_000, 64, 32L * 1024 * 1024, TimeSpan.FromMilliseconds(250));

    /// <summary>Gets the longest run time of one validation.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>Gets the most statements one validation may execute.</summary>
    public int MaxStatements { get; }

    /// <summary>Gets the deepest call nesting.</summary>
    public int MaxRecursionDepth { get; }

    /// <summary>Gets the most memory one validation may allocate.</summary>
    public long MaxMemoryBytes { get; }

    /// <summary>Gets the longest run time of one regular expression match.</summary>
    public TimeSpan RegexTimeout { get; }

    private static TimeSpan Positive(TimeSpan value, string name) =>
        value > TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(name);

    private static int Positive(int value, string name) =>
        value > 0 ? value : throw new ArgumentOutOfRangeException(name);

    private static long Positive(long value, string name) =>
        value > 0 ? value : throw new ArgumentOutOfRangeException(name);
}
