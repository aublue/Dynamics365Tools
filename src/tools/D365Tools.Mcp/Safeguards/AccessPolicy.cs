// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// Decides which tables and columns tools may touch. A table must be on the allow list (when one is set) and must
/// not be on the deny list; deny always wins. Column patterns are logical names with <c>*</c> wildcards, optionally
/// qualified with a table (<c>systemuser.*phone*</c>).
/// </summary>
public sealed class AccessPolicy
{
    /// <summary>Tables denied by default: free-text content that is a typical carrier of prompt injection.</summary>
    public static readonly IReadOnlyList<string> DefaultDeniedTables =
        ["annotation", "email", "activitymimeattachment", "post", "postcomment"];

    /// <summary>Column patterns denied by default: secret-like attributes.</summary>
    public static readonly IReadOnlyList<string> DefaultDeniedColumns =
        ["*password*", "*secret*", "*token*", "*credential*"];

    private readonly HashSet<string> _allowedTables;
    private readonly HashSet<string> _deniedTables;
    private readonly ColumnPattern[] _deniedColumns;

    /// <summary>Creates the policy.</summary>
    /// <param name="allowedTables">Allowed tables; empty allows every table that is not denied.</param>
    /// <param name="deniedTables">Denied tables.</param>
    /// <param name="deniedColumns">Denied column patterns.</param>
    public AccessPolicy(IEnumerable<string> allowedTables, IEnumerable<string> deniedTables, IEnumerable<string> deniedColumns)
    {
        _allowedTables = Normalize(allowedTables);
        _deniedTables = Normalize(deniedTables);
        _deniedColumns = [.. Normalize(deniedColumns).Select(ColumnPattern.Parse)];
    }

    /// <summary>Gets the policy with the default deny lists and no allow list.</summary>
    public static AccessPolicy Default { get; } = new([], DefaultDeniedTables, DefaultDeniedColumns);

    /// <summary>Gets the allowed tables (empty: all).</summary>
    public IReadOnlyCollection<string> AllowedTables => _allowedTables;

    /// <summary>Gets the denied tables.</summary>
    public IReadOnlyCollection<string> DeniedTables => _deniedTables;

    /// <summary>Returns whether the table may be used.</summary>
    /// <param name="table">The logical name.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public bool IsTableAllowed(string table)
    {
        var name = Key(table);
        return !_deniedTables.Contains(name) && (_allowedTables.Count == 0 || _allowedTables.Contains(name));
    }

    /// <summary>Returns whether the column is denied.</summary>
    /// <param name="table">The logical name of the table.</param>
    /// <param name="column">The logical name of the column.</param>
    /// <returns><see langword="true"/> when denied.</returns>
    public bool IsColumnDenied(string table, string column)
    {
        var tableName = Key(table);
        var columnName = Key(column);
        return _deniedColumns.Any(pattern => pattern.Matches(tableName, columnName));
    }

    /// <summary>Throws when the table may not be used.</summary>
    /// <param name="table">The logical name.</param>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.TableDenied"/>.</exception>
    public void EnsureTable(string table)
    {
        if (!IsTableAllowed(table))
        {
            throw new D365Exception(McpErrorKeys.TableDenied, new TranslationArgument("table", table));
        }
    }

    /// <summary>Throws when the column is denied.</summary>
    /// <param name="table">The logical name of the table.</param>
    /// <param name="column">The logical name of the column.</param>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.ColumnDenied"/>.</exception>
    public void EnsureColumn(string table, string column)
    {
        if (IsColumnDenied(table, column))
        {
            throw new D365Exception(
                McpErrorKeys.ColumnDenied,
                new TranslationArgument("table", table),
                new TranslationArgument("column", column));
        }
    }

    private static string Key(string name) => name.Trim().ToLowerInvariant();

    private static HashSet<string> Normalize(IEnumerable<string> names) =>
        new(names.Select(Key).Where(name => name.Length > 0), StringComparer.Ordinal);

    private sealed class ColumnPattern
    {
        private readonly Regex? _table;
        private readonly Regex _column;

        private ColumnPattern(Regex? table, Regex column)
        {
            _table = table;
            _column = column;
        }

        public static ColumnPattern Parse(string pattern)
        {
            var dot = pattern.IndexOf('.', StringComparison.Ordinal);
            return dot < 0
                ? new ColumnPattern(null, Glob(pattern))
                : new ColumnPattern(Glob(pattern[..dot]), Glob(pattern[(dot + 1)..]));
        }

        public bool Matches(string table, string column) =>
            (_table is null || _table.IsMatch(table)) && _column.IsMatch(column);

        private static Regex Glob(string glob) =>
            new(
                "^" + Regex.Escape(glob).Replace(@"\*", ".*", StringComparison.Ordinal) + "$",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));
    }
}
