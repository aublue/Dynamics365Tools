// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData.Schema;

/// <summary>
/// Orders the tables so that referenced tables come first. Key lookups and declared dependencies must be satisfied;
/// other lookups are satisfied when possible. A lookup that references its own or a later table (a self reference or
/// a cycle) is deferred: the import writes it in a second pass, after every row exists.
/// </summary>
internal static class TableOrder
{
    /// <summary>Orders the tables and marks the deferred lookups.</summary>
    /// <param name="tables">The tables in schema order.</param>
    /// <returns>The tables in import order.</returns>
    /// <exception cref="D365Exception">Key lookups or declared dependencies form a cycle (<see cref="ConfigDataErrorKeys.DependencyCycle"/>).</exception>
    public static IReadOnlyList<SchemaTable> Sort(IReadOnlyList<SchemaTable> tables)
    {
        var placed = new List<SchemaTable>();
        var remaining = tables.ToList();
        while (remaining.Count > 0)
        {
            var next = remaining.Find(table => Placed(placed, table.HardDependencies.Concat(table.SoftDependencies)))
                ?? remaining.Find(table => Placed(placed, table.HardDependencies))
                ?? throw new D365Exception(ConfigDataErrorKeys.DependencyCycle, new TranslationArgument("tables", string.Join(", ", remaining.Select(table => table.Name))));
            placed.Add(next);
            remaining.Remove(next);
        }

        var position = placed.Select((table, index) => (table.Name, index)).ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
        return placed.Select(table => table with { Deferred = Deferred(table, position) }).ToList();
    }

    private static bool Placed(List<SchemaTable> placed, IEnumerable<string> dependencies) =>
        dependencies.All(dependency => placed.Exists(table => table.Name == dependency));

    private static HashSet<string> Deferred(SchemaTable table, Dictionary<string, int> position) =>
        table.Columns
            .Where(column => column.Targets.Any(target => position.TryGetValue(target, out var other) && other >= position[table.Name]))
            .Select(column => column.Name)
            .ToHashSet(StringComparer.Ordinal);
}
