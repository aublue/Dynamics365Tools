// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Generators.IO;
using D365Tools.Generators.Metadata;

namespace D365Tools.Generators.Configuration;

/// <summary>Checks the <c>earlyBound</c> section of a configuration.</summary>
internal static class EarlyBoundConfigValidator
{
    private static readonly Regex ProjectFile = new(@"^[A-Za-z0-9_.-]+\.projitems\z", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>Returns one English message per problem.</summary>
    public static IEnumerable<string> Validate(EarlyBoundConfig? config, string root)
    {
        if (config is null)
        {
            return [];
        }

        var problems = new List<string>();
        AddIfOutside(root, "earlyBound.snapshot", config.Snapshot, problems);
        if (config.Tables.Count == 0)
        {
            problems.Add("earlyBound.tables needs at least one table; there is no \"generate everything\" default.");
        }

        problems.AddRange(Names("earlyBound.tables", config.Tables, MetadataNames.IsLogicalName, "a logical table name such as \"account\""));
        problems.AddRange(Names("earlyBound.customApis", config.CustomApis, MetadataNames.IsSchemaName, "a unique name such as \"acme_DoWork\""));
        problems.AddRange(ValidateCSharp(config.CSharp, root));
        if (config.TypeScript is { } typeScript)
        {
            AddIfOutside(root, "earlyBound.typescript.output", typeScript.Output, problems);
        }

        return problems;
    }

    private static IEnumerable<string> Names(string property, IReadOnlyList<string> names, Func<string, bool> isValid, string expected)
    {
        var invalid = names
            .Where(name => !isValid(name))
            .Select(name => $"{property}: \"{name}\" is not {expected}.");
        var duplicates = names
            .GroupBy(name => name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"{property}: \"{group.Key}\" is listed more than once.");
        return invalid.Concat(duplicates);
    }

    private static List<string> ValidateCSharp(EarlyBoundCSharpConfig? csharp, string root)
    {
        var problems = new List<string>();
        if (csharp is null)
        {
            return problems;
        }

        AddIfOutside(root, "earlyBound.csharp.output", csharp.Output, problems);
        if (!csharp.Namespace.Split('.').All(MetadataNames.IsSchemaName))
        {
            problems.Add($"earlyBound.csharp.namespace \"{csharp.Namespace}\" is not a valid C# namespace.");
        }

        if (!ProjectFile.IsMatch(csharp.ProjectFile))
        {
            problems.Add($"earlyBound.csharp.projectFile \"{csharp.ProjectFile}\" must be a plain file name ending in \".projitems\".");
        }

        return problems;
    }

    private static void AddIfOutside(string root, string property, string value, List<string> problems)
    {
        if (!RelativePath.StaysInside(root, value))
        {
            problems.Add($"{property} \"{value}\" must stay inside the directory of the configuration file.");
        }
    }
}
