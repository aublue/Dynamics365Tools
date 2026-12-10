// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>Names and option values must be unique within their container.</summary>
internal sealed class DuplicateRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot)
    {
        var tables = snapshot.Tables.SelectMany(table => Duplicates(SnapshotFiles.Of(snapshot, table), TableEntries(table)));
        var optionSets = Duplicates(
            SnapshotFiles.OptionSets(snapshot),
            snapshot.OptionSets.Select(optionSet => ("option set", optionSet.Name))
                .Concat(snapshot.OptionSets.SelectMany(optionSet => Values($"option set \"{optionSet.Name}\"", optionSet.Options))));
        var customApis = Duplicates(SnapshotFiles.CustomApis(snapshot), snapshot.CustomApis.SelectMany(ApiEntries));
        return tables.Concat(optionSets).Concat(customApis);
    }

    private static IEnumerable<Diagnostic> Duplicates(string file, IEnumerable<(string What, string Name)> entries) =>
        entries
            .GroupBy(entry => entry)
            .Where(group => group.Count() > 1)
            .Select(group => new Diagnostic(
                DiagnosticCodes.MetadataDuplicate,
                $"The {group.Key.What} \"{group.Key.Name}\" occurs {group.Count()} times.",
                file));

    private static IEnumerable<(string What, string Name)> Values(string owner, IEnumerable<OptionMetadata> options) =>
        options.Select(option => ("option value of " + owner, option.Value.ToString(CultureInfo.InvariantCulture)));

    private static IEnumerable<(string What, string Name)> TableEntries(TableMetadata table) =>
        table.Attributes.Select(attribute => ("attribute", attribute.LogicalName))
            .Concat(table.Keys.Select(key => ("key", key.LogicalName)))
            .Concat(table.OneToMany.Select(relationship => ("one-to-many relationship", relationship.SchemaName)))
            .Concat(table.ManyToOne.Select(relationship => ("many-to-one relationship", relationship.SchemaName)))
            .Concat(table.ManyToMany.Select(relationship => ("many-to-many relationship", relationship.SchemaName)))
            .Concat(table.Attributes.SelectMany(attribute => Values($"attribute \"{attribute.LogicalName}\"", attribute.Options ?? [])))
            .Concat(table.Forms.Select(form => ("form", form.Id)))
            .Concat(table.Forms.SelectMany(FormEntries));

    private static IEnumerable<(string What, string Name)> FormEntries(FormMetadata form) =>
        form.Tabs.Select(tab => ($"tab of form \"{form.Name}\"", tab.Name))
            .Concat(form.Tabs.SelectMany(tab => tab.Sections).Select(section => ($"section of form \"{form.Name}\"", section.Name)))
            .Concat(form.Controls.Select(control => ($"control of form \"{form.Name}\"", control.Id)));

    private static IEnumerable<(string What, string Name)> ApiEntries(CustomApiMetadata api) =>
        new[] { ("custom API", api.UniqueName) }
            .Concat(api.RequestParameters.Select(field => ($"request parameter of \"{api.UniqueName}\"", field.UniqueName)))
            .Concat(api.ResponseProperties.Select(field => ($"response property of \"{api.UniqueName}\"", field.UniqueName)));
}
