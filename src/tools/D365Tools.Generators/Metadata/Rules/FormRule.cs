// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>
/// Forms need a lower-case GUID as id and names for their tabs, sections and controls; every control is either
/// bound to a column of the table or names the kind of an unbound control.
/// </summary>
internal sealed class FormRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot) =>
        snapshot.Tables.SelectMany(table => table.Forms
            .SelectMany(form => Check(table, form))
            .Select(problem => new Diagnostic(problem.Code, problem.Message, SnapshotFiles.Of(snapshot, table))));

    private static IEnumerable<(string Code, string Message)> Check(TableMetadata table, FormMetadata form)
    {
        var columns = table.Attributes.Select(attribute => attribute.LogicalName).ToHashSet(StringComparer.Ordinal);
        var id = Guid.TryParseExact(form.Id, "D", out var parsed) && parsed.ToString("D") == form.Id
            ? []
            : new[] { (DiagnosticCodes.MetadataInvalid, $"The form \"{form.Name}\" has the id \"{form.Id}\", which is not a lower-case GUID.") };
        var unnamed = form.Tabs.Select(tab => (What: "tab", Name: tab.Name))
            .Concat(form.Tabs.SelectMany(tab => tab.Sections).Select(section => (What: "section", Name: section.Name)))
            .Concat(form.Controls.Select(control => (What: "control", Name: control.Id)))
            .Where(entry => entry.Name.Length == 0)
            .Select(entry => (DiagnosticCodes.MetadataInvalidName, $"The form \"{form.Name}\" has a {entry.What} without a name."));
        return id.Concat(unnamed).Concat(form.Controls.SelectMany(control => Check(form, control, columns)));
    }

    private static IEnumerable<(string Code, string Message)> Check(FormMetadata form, FormControlMetadata control, HashSet<string> columns)
    {
        if (control.Column is null == control.Kind is null)
        {
            yield return (DiagnosticCodes.MetadataInvalid, $"The control \"{control.Id}\" of the form \"{form.Name}\" needs either \"column\" or \"kind\".");
        }
        else if (control.Column is { } column && !columns.Contains(column))
        {
            yield return (DiagnosticCodes.MetadataUnknownReference, $"The control \"{control.Id}\" of the form \"{form.Name}\" is bound to the column \"{column}\", which the table does not have.");
        }
    }
}

/// <summary>Forms and navigation property names are part of format version 2; older files must not use them.</summary>
internal sealed class FormatVersionRule : ISnapshotRule
{
    /// <summary>The format version that introduced forms and navigation property names.</summary>
    internal const int FormsVersion = 2;

    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot) =>
        snapshot.Tables
            .Where(table => table.FormatVersion < FormsVersion && UsesVersion2(table))
            .Select(table => new Diagnostic(
                DiagnosticCodes.MetadataInvalid,
                $"The file uses forms or navigation properties, which need format version {FormsVersion}; it has version {table.FormatVersion}.",
                SnapshotFiles.Of(snapshot, table)));

    private static bool UsesVersion2(TableMetadata table) =>
        table.Forms.Count > 0 ||
        table.OneToMany.Select(relationship => relationship.NavigationProperty)
            .Concat(table.ManyToOne.Select(relationship => relationship.NavigationProperty))
            .Concat(table.ManyToMany.Select(relationship => relationship.NavigationProperty))
            .Any(name => name is not null);
}
