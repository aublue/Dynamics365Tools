// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Generators.Diagnostics;

/// <summary>
/// A problem found while reading or validating generator inputs. Every diagnostic is an error: generation stops
/// and nothing is written.
/// </summary>
/// <param name="Code">The stable key of the problem, one of <see cref="DiagnosticCodes"/>.</param>
/// <param name="Message">The English message for developers.</param>
/// <param name="File">The input file, relative to the configuration directory, if the problem has one.</param>
public sealed record Diagnostic(string Code, string Message, string? File = null)
{
    /// <summary>Formats the diagnostic as one line: <c>file: error code: message</c>.</summary>
    /// <returns>The line.</returns>
    public override string ToString()
    {
        var line = $"error {Code}: {Message}";
        return File is null ? line : $"{File}: {line}";
    }
}
