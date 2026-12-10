// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Generators.Configuration;

/// <summary>
/// Early-bound generation from a committed metadata snapshot. Only the tables and custom APIs listed here are
/// generated; there is no "generate everything" switch.
/// </summary>
public sealed record EarlyBoundConfig
{
    /// <summary>Gets the snapshot folder with <c>tables/</c>, <c>optionsets.json</c> and <c>customapis.json</c>.</summary>
    public required string Snapshot { get; init; }

    /// <summary>Gets the logical names of the tables to generate.</summary>
    public required IReadOnlyList<string> Tables { get; init; }

    /// <summary>Gets the unique names of the custom APIs to generate.</summary>
    public IReadOnlyList<string> CustomApis { get; init; } = [];

    /// <summary>Gets the LCID of the labels that name enum members and fill documentation comments.</summary>
    public int LabelLanguage { get; init; } = 1033;

    /// <summary>Gets the C# output, if any.</summary>
    public EarlyBoundCSharpConfig? CSharp { get; init; }

    /// <summary>Gets the TypeScript output, if any.</summary>
    public EarlyBoundTypeScriptConfig? TypeScript { get; init; }
}

/// <summary>Settings of the early-bound TypeScript output (table constants, choices, row and form types).</summary>
public sealed record EarlyBoundTypeScriptConfig
{
    /// <summary>Gets the output directory; the generator owns it.</summary>
    public required string Output { get; init; }
}

/// <summary>Settings of the early-bound C# output.</summary>
public sealed record EarlyBoundCSharpConfig
{
    /// <summary>Gets the output directory; the generator owns it.</summary>
    public required string Output { get; init; }

    /// <summary>Gets the namespace of the generated types.</summary>
    public required string Namespace { get; init; }

    /// <summary>Gets the file name of the generated shared project that plug-in and tool projects import.</summary>
    public string ProjectFile { get; init; } = "EarlyBound.projitems";

    /// <summary>
    /// Gets a value indicating whether to emit the assembly-level proxy types attribute. Switch it off when the
    /// importing assembly declares the attribute itself.
    /// </summary>
    public bool ProxyTypesAssembly { get; init; } = true;
}
