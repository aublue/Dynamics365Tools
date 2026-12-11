// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Solutions.Customizing;

/// <summary>A column of a view's grid.</summary>
/// <param name="Name">The attribute, or <c>alias.attribute</c> for a column of a linked table.</param>
/// <param name="Width">The width in pixels.</param>
public sealed record ViewColumn(string Name, int Width);

/// <summary>A sort order of a view (columns of the view's table only).</summary>
/// <param name="Column">The attribute.</param>
/// <param name="Descending">Whether the order is descending.</param>
public sealed record ViewSort(string Column, bool Descending);

/// <summary>A filter condition.</summary>
/// <param name="Column">The attribute; <c>alias.attribute</c> in the view's root filter for a column of a linked table.</param>
/// <param name="Operator">The FetchXML operator (<c>eq</c>, <c>like</c>, <c>last-x-days</c> ...).</param>
/// <param name="Values">The values as FetchXML text; empty for operators without value.</param>
public sealed record ViewCondition(string Column, string Operator, IReadOnlyList<string> Values);

/// <summary>A filter: conditions and nested filters joined by <paramref name="Type"/>.</summary>
/// <param name="Type"><c>and</c> or <c>or</c>.</param>
/// <param name="Conditions">The conditions.</param>
/// <param name="Filters">The nested filters.</param>
public sealed record ViewFilter(string Type, IReadOnlyList<ViewCondition> Conditions, IReadOnlyList<ViewFilter> Filters)
{
    /// <summary>Gets a value indicating whether this is the quick find filter (<c>isquickfindfields="1"</c>).</summary>
    public bool QuickFind { get; init; }
}

/// <summary>A linked table (<c>link-entity</c>).</summary>
/// <param name="Alias">The alias that columns and conditions use.</param>
/// <param name="Table">The linked table.</param>
/// <param name="From">The attribute of the linked table.</param>
/// <param name="To">The attribute of the parent table.</param>
/// <param name="LinkType"><c>inner</c> or <c>outer</c>.</param>
public sealed record ViewLink(string Alias, string Table, string From, string To, string LinkType)
{
    /// <summary>Gets the filter on the linked table, if any.</summary>
    public ViewFilter? Filter { get; init; }

    /// <summary>Gets the tables linked to this one.</summary>
    public IReadOnlyList<ViewLink> Links { get; init; } = [];
}

/// <summary>The grid settings of a view's layout.</summary>
/// <param name="ObjectTypeCode">The <c>object</c> attribute: the type code of the table.</param>
/// <param name="Jump">The <c>jump</c> attribute: the column that opens the record.</param>
/// <param name="RowId">The <c>id</c> of the row: the primary key column.</param>
public sealed record ViewLayout(string? ObjectTypeCode, string? Jump, string? RowId);

/// <summary>The structured content of a view.</summary>
/// <param name="Columns">The grid columns in display order.</param>
/// <param name="Sort">The sort orders.</param>
/// <param name="Filter">The filter of the view's table, if any.</param>
/// <param name="Links">The linked tables.</param>
public sealed record ViewShape(IReadOnlyList<ViewColumn> Columns, IReadOnlyList<ViewSort> Sort, ViewFilter? Filter, IReadOnlyList<ViewLink> Links);

/// <summary>A structured change of a view: every given section replaces the current one; null sections stay.</summary>
public sealed record ViewSpec
{
    /// <summary>Gets the new grid columns in display order (the fetched attributes follow them).</summary>
    public IReadOnlyList<ViewColumn>? Columns { get; init; }

    /// <summary>Gets the new sort orders.</summary>
    public IReadOnlyList<ViewSort>? Sort { get; init; }

    /// <summary>Gets a value indicating whether the filter is replaced (by <see cref="Filter"/>, or removed when that is null).</summary>
    public bool ReplacesFilter { get; init; }

    /// <summary>Gets the new filter of the view's table.</summary>
    public ViewFilter? Filter { get; init; }

    /// <summary>Gets the new linked tables.</summary>
    public IReadOnlyList<ViewLink>? Links { get; init; }

    /// <summary>Gets a value indicating whether the change has no section.</summary>
    public bool IsEmpty => Columns is null && Sort is null && !ReplacesFilter && Links is null;
}

/// <summary>A column of a table as far as views need it.</summary>
/// <param name="ValidForRead">The column can be queried.</param>
/// <param name="ValidForGrid">The column can be shown in a grid.</param>
public sealed record ViewColumnInfo(bool ValidForRead, bool ValidForGrid);

/// <summary>A table as far as views need it.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="ObjectTypeCode">The type code.</param>
/// <param name="PrimaryId">The primary key column.</param>
/// <param name="PrimaryName">The primary name column, if any.</param>
/// <param name="Attributes">The columns by logical name.</param>
public sealed record ViewTable(string Name, int ObjectTypeCode, string PrimaryId, string? PrimaryName, IReadOnlyDictionary<string, ViewColumnInfo> Attributes);

/// <summary>The metadata a view is checked against.</summary>
public sealed class ViewSchema
{
    private readonly Dictionary<string, ViewTable> _tables;

    /// <summary>Creates the schema.</summary>
    /// <param name="tables">The tables.</param>
    public ViewSchema(IEnumerable<ViewTable> tables)
    {
        _tables = tables.ToDictionary(table => table.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Finds a table.</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The table, or null.</returns>
    public ViewTable? Table(string name) => _tables.GetValueOrDefault(name);
}

/// <summary>The query types of system views (<c>savedquery.querytype</c>) and their names in tool output.</summary>
public static class ViewQueryTypes
{
    /// <summary>A public view, shown in the view selector.</summary>
    public const int Public = 0;

    /// <summary>The advanced find view.</summary>
    public const int AdvancedFind = 1;

    /// <summary>The associated view (sub-grids of related records).</summary>
    public const int Associated = 2;

    /// <summary>The quick find view.</summary>
    public const int QuickFind = 4;

    /// <summary>The lookup view.</summary>
    public const int Lookup = 64;

    private static readonly Dictionary<int, string> Names = new()
    {
        [Public] = "public",
        [AdvancedFind] = "advancedFind",
        [Associated] = "associated",
        [QuickFind] = "quickFind",
        [8] = "reporting",
        [16] = "offlineFilters",
        [Lookup] = "lookup",
        [128] = "appointmentBook",
        [256] = "outlookFilters",
        [512] = "addressBookFilters",
        [1024] = "mainWithoutSubject",
        [2048] = "other",
        [4096] = "interactiveWorkflow",
        [8192] = "offlineTemplate",
        [16384] = "customDefined",
        [65536] = "exportFieldTranslations",
        [131072] = "outlookTemplate",
    };

    /// <summary>The name of a query type, or <c>other</c> for unknown codes.</summary>
    /// <param name="queryType">The code.</param>
    /// <returns>The name.</returns>
    public static string Name(int queryType) => Names.GetValueOrDefault(queryType, "other");

    /// <summary>The code of a query type name.</summary>
    /// <param name="name">The name, as <see cref="Name"/> writes it.</param>
    /// <returns>The code, or null for an unknown name.</returns>
    public static int? Code(string name) =>
        Names.Where(pair => string.Equals(pair.Value, name, StringComparison.OrdinalIgnoreCase)).Select(pair => (int?)pair.Key).FirstOrDefault();
}
