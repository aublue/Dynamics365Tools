// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>Checks a form for problems that break it or hide controls: duplicate ids and names, unrendered cells, unknown columns.</summary>
public static class FormChecks
{
    /// <summary>Lists the problems of a form.</summary>
    /// <param name="form">The form.</param>
    /// <param name="table">The table, for messages.</param>
    /// <param name="columns">The columns of the table by logical name, or null to skip the metadata checks.</param>
    /// <returns>The problems, in a stable order.</returns>
    public static IReadOnlyList<D365Error> Check(FormDocument form, string table, IReadOnlyDictionary<string, FormColumn>? columns)
    {
        ArgumentNullException.ThrowIfNull(form);
        var problems = Duplicates(form).ToList();
        problems.AddRange(form.Grids().SelectMany(grid => FormLayout.Resolve(grid.Section).Placements
            .Where(placement => placement.State == FormCellState.Dropped && !placement.Cell.IsEmpty)
            .Select(placement => new D365Error(CustomizingErrorKeys.FormCellDropped, new TranslationArgument("control", placement.Cell.Name), new TranslationArgument("section", grid.Section.Name)))));
        if (columns is not null)
        {
            problems.AddRange(Fields(form).Select(field => Column(table, field, columns)).OfType<D365Error>());
        }

        return problems;
    }

    /// <summary>Throws the first duplicate id or name.</summary>
    /// <param name="form">The form.</param>
    /// <exception cref="D365Exception">An id or name is used twice.</exception>
    public static void EnsureUniqueIds(FormDocument form)
    {
        if (Duplicates(form).FirstOrDefault() is { } duplicate)
        {
            throw new D365Exception(duplicate);
        }
    }

    private static IEnumerable<D365Error> Duplicates(FormDocument form)
    {
        var cells = form.Cells().Select(location => location.Cell).ToList();
        return Twice("control id", cells.Select(cell => cell.Control?.Id).OfType<string>().Where(id => id.Length > 0))
            .Concat(Twice("cell id", cells.Select(cell => cell.Id).Where(id => id.Length > 0)))
            .Concat(Twice("section name", form.Tabs.SelectMany(tab => tab.Sections).Select(section => section.Name).Where(name => name.Length > 0)))
            .Concat(Twice("tab name", form.Tabs.Select(tab => tab.Name).Where(name => name.Length > 0)));
    }

    private static IEnumerable<D365Error> Twice(string kind, IEnumerable<string> values) =>
        values.GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => new D365Error(CustomizingErrorKeys.FormDuplicateId, new TranslationArgument("kind", kind), new TranslationArgument("id", group.Key)));

    private static IEnumerable<string> Fields(FormDocument form) =>
        form.Cells().Select(location => location.Cell.Control)
            .Where(control => control?.Kind == FormControlKinds.Field)
            .Select(control => control!.DataField!)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static D365Error? Column(string table, string field, IReadOnlyDictionary<string, FormColumn> columns)
    {
        if (!columns.TryGetValue(field, out var column))
        {
            return new D365Error(CustomizingErrorKeys.FormColumnUnknown, new TranslationArgument("table", table), new TranslationArgument("column", field));
        }

        return column.ValidForForm ? null : new D365Error(CustomizingErrorKeys.FormColumnNotForForm, new TranslationArgument("column", field), new TranslationArgument("type", column.Type));
    }
}
