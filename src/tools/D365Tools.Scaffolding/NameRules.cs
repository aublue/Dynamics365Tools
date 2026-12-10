// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>Validates and converts the names that the scaffolding commands take.</summary>
public static partial class NameRules
{
    /// <summary>Requires PascalCase: an upper-case letter, then letters and digits.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name.</returns>
    public static string PascalCase(string name) =>
        PascalPattern().IsMatch(name) ? name : throw new D365Exception(ScaffoldErrorKeys.NameNotPascalCase, new TranslationArgument("name", name));

    /// <summary>Requires a table logical name: lower-case letters, digits and underscores, starting with a letter.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name.</returns>
    public static string LogicalName(string name) =>
        LogicalPattern().IsMatch(name) ? name : throw new D365Exception(ScaffoldErrorKeys.NameNotLogicalName, new TranslationArgument("name", name));

    /// <summary>Requires a custom API unique name with a publisher prefix, for example <c>acme_CalculateScore</c>.</summary>
    /// <param name="name">The unique name.</param>
    /// <returns>The name.</returns>
    public static string CustomApi(string name) =>
        CustomApiPattern().IsMatch(name) ? name : throw new D365Exception(ScaffoldErrorKeys.NameNotCustomApi, new TranslationArgument("name", name));

    /// <summary>The part of a custom API unique name after the publisher prefix, with an upper-case first letter.</summary>
    /// <param name="uniqueName">A valid unique name.</param>
    /// <returns>The PascalCase name.</returns>
    public static string CustomApiBaseName(string uniqueName)
    {
        return UpperFirst(uniqueName[(uniqueName.IndexOf('_', System.StringComparison.Ordinal) + 1)..]);
    }

    /// <summary>Converts PascalCase to kebab-case, for file names.</summary>
    /// <param name="name">A PascalCase name.</param>
    /// <returns>The kebab-case name.</returns>
    public static string Kebab(string name) =>
        UpperLetter().Replace(name, match => (match.Index == 0 ? string.Empty : "-") + match.Value.ToLowerInvariant());

    /// <summary>Upper-cases the first letter.</summary>
    /// <param name="name">A non-empty name.</param>
    /// <returns>The name with an upper-case first letter.</returns>
    public static string UpperFirst(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>Converts PascalCase to camelCase.</summary>
    /// <param name="name">A PascalCase name.</param>
    /// <returns>The camelCase name.</returns>
    public static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*\\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PascalPattern();

    [GeneratedRegex("^[a-z][a-z0-9_]*\\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LogicalPattern();

    [GeneratedRegex("^[a-z][a-z0-9]{1,7}_[A-Za-z][A-Za-z0-9]*\\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CustomApiPattern();

    [GeneratedRegex("[A-Z]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UpperLetter();
}
