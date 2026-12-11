// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>
/// Error keys of the ribbon and option customizing helpers. Shared by <c>dvt</c> and the MCP server; both keep the
/// English texts in their <c>i18n/en.json</c>, and tests keep both in sync.
/// </summary>
public static class CustomizingErrorKeys
{
    /// <summary>The ribbon XML is not well-formed. Placeholder: <c>{reason}</c>.</summary>
    public static readonly TranslationKey RibbonXmlInvalid = new("customizing.ribbon.xmlInvalid");

    /// <summary>The ribbon XML has another root than <c>RibbonDiffXml</c>. Placeholder: <c>{element}</c>.</summary>
    public static readonly TranslationKey RibbonRootInvalid = new("customizing.ribbon.rootInvalid");

    /// <summary>A required section of the ribbon XML is missing. Placeholder: <c>{element}</c>.</summary>
    public static readonly TranslationKey RibbonElementMissing = new("customizing.ribbon.elementMissing");

    /// <summary>An id is used twice. Placeholder: <c>{id}</c>.</summary>
    public static readonly TranslationKey RibbonDuplicateId = new("customizing.ribbon.duplicateId");

    /// <summary>A control refers to an undefined command. Placeholder: <c>{command}</c>.</summary>
    public static readonly TranslationKey RibbonCommandUnknown = new("customizing.ribbon.commandUnknown");

    /// <summary>A command refers to an undefined rule. Placeholder: <c>{rule}</c>.</summary>
    public static readonly TranslationKey RibbonRuleUnknown = new("customizing.ribbon.ruleUnknown");

    /// <summary>A text refers to an undefined localized label. Placeholder: <c>{label}</c>.</summary>
    public static readonly TranslationKey RibbonLabelUnknown = new("customizing.ribbon.labelUnknown");

    /// <summary>A referenced web resource does not exist. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey RibbonWebResourceUnknown = new("customizing.ribbon.webResourceUnknown");

    /// <summary>The exported solution zip lacks a part or is unreadable. Placeholder: <c>{part}</c>.</summary>
    public static readonly TranslationKey SolutionZipInvalid = new("customizing.solution.zipInvalid");

    /// <summary>The component is not part of the solution. Placeholders: <c>{component}</c>, <c>{solution}</c>.</summary>
    public static readonly TranslationKey ComponentNotInSolution = new("customizing.solution.componentMissing");

    /// <summary>A choice has no option with the value. Placeholders: <c>{choice}</c>, <c>{value}</c>.</summary>
    public static readonly TranslationKey OptionUnknown = new("customizing.option.unknown");

    /// <summary>The unpacked solution has no ribbon for the table. Placeholders: <c>{table}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey RepositoryTableNotFound = new("customizing.repository.tableNotFound");
}
