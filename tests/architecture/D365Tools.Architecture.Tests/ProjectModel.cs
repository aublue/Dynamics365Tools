// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace D365Tools.Architecture.Tests;

/// <summary>A package or project reference, optionally restricted by an MSBuild condition.</summary>
/// <param name="Include">The package id or the referenced project path.</param>
/// <param name="Condition">The combined item and item group condition, or an empty string.</param>
internal sealed record ReferenceItem(string Include, string Condition)
{
    private static readonly Regex TargetFrameworkComparison = new(
        @"\$\(TargetFramework\)'\s*(?<op>==|!=)\s*'(?<value>[^']+)'",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    /// <summary>
    /// Evaluates the simple <c>$(TargetFramework)</c> comparisons used in this repository.
    /// Conditions that are not understood apply to every target framework (the conservative choice).
    /// </summary>
    /// <param name="tfm">The target framework moniker.</param>
    /// <returns>True when the reference is active for <paramref name="tfm"/>.</returns>
    public bool AppliesTo(string tfm)
    {
        return TargetFrameworkComparison.Matches(Condition).All(match =>
            (match.Groups["value"].Value == tfm) == (match.Groups["op"].Value == "=="));
    }
}

/// <summary>The parts of a project file that the architecture rules need.</summary>
/// <param name="Path">The absolute project file path.</param>
/// <param name="TargetFrameworks">The target frameworks of the project.</param>
/// <param name="Packages">The package references.</param>
/// <param name="ProjectReferences">The project references with absolute paths in <see cref="ReferenceItem.Include"/>.</param>
internal sealed record ProjectModel(
    string Path,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<ReferenceItem> Packages,
    IReadOnlyList<ReferenceItem> ProjectReferences);
