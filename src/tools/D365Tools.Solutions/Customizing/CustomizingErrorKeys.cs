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

    /// <summary>The view XML is not well-formed. Placeholder: <c>{reason}</c>.</summary>
    public static readonly TranslationKey ViewXmlInvalid = new("customizing.view.xmlInvalid");

    /// <summary>The FetchXML lacks a <c>fetch</c> root with exactly one named <c>entity</c>.</summary>
    public static readonly TranslationKey ViewFetchInvalid = new("customizing.view.fetchInvalid");

    /// <summary>The layout XML lacks a <c>grid</c> root with a <c>row</c>.</summary>
    public static readonly TranslationKey ViewLayoutInvalid = new("customizing.view.layoutInvalid");

    /// <summary>The FetchXML queries another table. Placeholders: <c>{table}</c>, <c>{expected}</c>.</summary>
    public static readonly TranslationKey ViewTableMismatch = new("customizing.view.tableMismatch");

    /// <summary>The row id is not a fetched attribute. Placeholder: <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewRowIdNotFetched = new("customizing.view.rowIdNotFetched");

    /// <summary>A grid column is listed twice. Placeholder: <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnDuplicate = new("customizing.view.columnDuplicate");

    /// <summary>A grid column has no positive width. Placeholder: <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnWidthInvalid = new("customizing.view.columnWidthInvalid");

    /// <summary>A grid column is not fetched. Placeholder: <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnNotFetched = new("customizing.view.columnNotFetched");

    /// <summary>An alias names no link-entity. Placeholder: <c>{alias}</c>.</summary>
    public static readonly TranslationKey ViewAliasUnknown = new("customizing.view.aliasUnknown");

    /// <summary>A condition operator is unknown. Placeholder: <c>{operator}</c>.</summary>
    public static readonly TranslationKey ViewOperatorUnknown = new("customizing.view.operatorUnknown");

    /// <summary>A condition has the wrong number of values. Placeholders: <c>{operator}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewOperatorValues = new("customizing.view.operatorValues");

    /// <summary>A quick find view lacks its search filter. Placeholder: <c>{placeholder}</c>.</summary>
    public static readonly TranslationKey ViewQuickFindMissing = new("customizing.view.quickFindMissing");

    /// <summary>A view other than quick find searches. Placeholder: <c>{placeholder}</c>.</summary>
    public static readonly TranslationKey ViewQuickFindNotAllowed = new("customizing.view.quickFindNotAllowed");

    /// <summary>A table of the view does not exist. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey ViewTableUnknown = new("customizing.view.tableUnknown");

    /// <summary>The grid object is not the table's type code. Placeholders: <c>{value}</c>, <c>{expected}</c>.</summary>
    public static readonly TranslationKey ViewObjectTypeMismatch = new("customizing.view.objectTypeMismatch");

    /// <summary>The row id is not the primary key. Placeholders: <c>{value}</c>, <c>{expected}</c>.</summary>
    public static readonly TranslationKey ViewRowIdMismatch = new("customizing.view.rowIdMismatch");

    /// <summary>The jump column is not the primary name. Placeholders: <c>{value}</c>, <c>{expected}</c>.</summary>
    public static readonly TranslationKey ViewJumpMismatch = new("customizing.view.jumpMismatch");

    /// <summary>A column does not exist. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnUnknown = new("customizing.view.columnUnknown");

    /// <summary>A column cannot be queried. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnNotReadable = new("customizing.view.columnNotReadable");

    /// <summary>A column cannot be shown in a grid. Placeholders: <c>{table}</c>, <c>{column}</c>.</summary>
    public static readonly TranslationKey ViewColumnNotForGrid = new("customizing.view.columnNotForGrid");

    /// <summary>The unpacked solution has no views for the table. Placeholders: <c>{table}</c>, <c>{path}</c>.</summary>
    public static readonly TranslationKey RepositoryViewsNotFound = new("customizing.repository.viewsNotFound");

    /// <summary>No view has the id or name. Placeholder: <c>{view}</c>.</summary>
    public static readonly TranslationKey RepositoryViewNotFound = new("customizing.repository.viewNotFound");
}
