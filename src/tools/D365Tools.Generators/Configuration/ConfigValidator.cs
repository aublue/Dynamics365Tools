// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.Configuration;

/// <summary>Checks the values of a configuration that JSON deserialization cannot check.</summary>
internal static class ConfigValidator
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly Regex LanguageTag = new(@"^[a-z]{2,3}(-[a-z0-9]+)*\z", RegexOptions.None, Timeout);
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.None, Timeout);
    private static readonly Regex FileName = new(@"^[A-Za-z0-9_.-]+\.ts\z", RegexOptions.None, Timeout);

    /// <summary>Returns one English message per problem.</summary>
    public static IReadOnlyList<string> Validate(GeneratorConfig config, string root)
    {
        var problems = new List<string>();
        if (config.I18n is { } i18n)
        {
            ValidateLanguages(i18n, problems);
            ValidatePath(root, "i18n.source", i18n.Source, problems);
            if (i18n.References.Count == 0)
            {
                problems.Add("i18n.references needs at least one glob of files that use the generated keys.");
            }

            ValidateCSharp(root, i18n.CSharp, problems);
            ValidateTypeScript(root, i18n.TypeScript, problems);
        }

        problems.AddRange(EarlyBoundConfigValidator.Validate(config.EarlyBound, root));
        return problems;
    }

    private static void ValidateLanguages(I18nConfig i18n, List<string> problems)
    {
        problems.AddRange(i18n.Languages
            .Where(language => !LanguageTag.IsMatch(language))
            .Select(language => $"i18n.languages: \"{language}\" is not a lower-case language tag such as \"en\" or \"de-at\"."));
        problems.AddRange(i18n.Languages
            .GroupBy(language => language, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"i18n.languages: \"{group.Key}\" is listed more than once."));
        if (!i18n.Languages.Contains(i18n.DefaultLanguage, StringComparer.Ordinal))
        {
            problems.Add($"i18n.defaultLanguage \"{i18n.DefaultLanguage}\" must be one of i18n.languages.");
        }
    }

    private static void ValidateCSharp(string root, CSharpOutputConfig? csharp, List<string> problems)
    {
        if (csharp is null)
        {
            return;
        }

        ValidatePath(root, "i18n.csharp.output", csharp.Output, problems);
        if (!csharp.Namespace.Split('.').All(Identifier.IsMatch))
        {
            problems.Add($"i18n.csharp.namespace \"{csharp.Namespace}\" is not a valid C# namespace.");
        }

        ValidateIdentifier("i18n.csharp.keysClass", csharp.KeysClass, problems);
        ValidateIdentifier("i18n.csharp.catalogClass", csharp.CatalogClass, problems);
    }

    private static void ValidateTypeScript(string root, TypeScriptOutputConfig? typeScript, List<string> problems)
    {
        if (typeScript is null)
        {
            return;
        }

        ValidatePath(root, "i18n.typescript.output", typeScript.Output, problems);
        if (!FileName.IsMatch(typeScript.FileName))
        {
            problems.Add($"i18n.typescript.fileName \"{typeScript.FileName}\" must be a plain file name ending in \".ts\".");
        }
    }

    private static void ValidateIdentifier(string property, string value, List<string> problems)
    {
        if (!Identifier.IsMatch(value))
        {
            problems.Add($"{property} \"{value}\" is not a valid C# identifier.");
        }
    }

    private static void ValidatePath(string root, string property, string value, List<string> problems)
    {
        if (!RelativePath.StaysInside(root, value))
        {
            problems.Add($"{property} \"{value}\" must stay inside the directory of the configuration file.");
        }
    }
}
