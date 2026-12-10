// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>
/// Names become identifiers and string constants in generated code, so logical names must be lower-case
/// identifiers and schema or unique names must be ASCII identifiers. Table and custom API names are checked with
/// the configuration, which lists them.
/// </summary>
internal sealed class NameFormatRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot)
    {
        var tables = snapshot.Tables.SelectMany(table => Problems(SnapshotFiles.Of(snapshot, table), TableNames(table)));
        var optionSets = Problems(
            SnapshotFiles.OptionSets(snapshot),
            snapshot.OptionSets.Select(optionSet => Schema("option set", optionSet.Name)));
        var customApis = Problems(SnapshotFiles.CustomApis(snapshot), snapshot.CustomApis.SelectMany(ApiNames));
        return tables.Concat(optionSets).Concat(customApis);
    }

    private static IEnumerable<Diagnostic> Problems(string file, IEnumerable<(string What, string Name, bool Logical)> names) =>
        names
            .Where(entry => !(entry.Logical ? MetadataNames.IsLogicalName(entry.Name) : MetadataNames.IsSchemaName(entry.Name)))
            .Select(entry => new Diagnostic(
                DiagnosticCodes.MetadataInvalidName,
                $"The {entry.What} \"{entry.Name}\" is not a valid {(entry.Logical ? "logical" : "schema")} name.",
                file));

    private static (string What, string Name, bool Logical) Logical(string what, string name) => (what, name, true);

    private static (string What, string Name, bool Logical) Schema(string what, string name) => (what, name, false);

    private static IEnumerable<(string What, string Name, bool Logical)> TableNames(TableMetadata table)
    {
        var attributes = table.Attributes.SelectMany(attribute => new[]
        {
            Logical("attribute", attribute.LogicalName),
            Schema($"schema name of attribute \"{attribute.LogicalName}\"", attribute.SchemaName),
        }.Concat((attribute.Targets ?? []).Select(target => Logical($"target of attribute \"{attribute.LogicalName}\"", target))));
        var keys = table.Keys.SelectMany(key => new[]
        {
            Logical("key", key.LogicalName),
            Schema($"schema name of key \"{key.LogicalName}\"", key.SchemaName),
        });
        var relationships = table.OneToMany.Select(relationship => relationship.SchemaName)
            .Concat(table.ManyToOne.Select(relationship => relationship.SchemaName))
            .Concat(table.ManyToMany.Select(relationship => relationship.SchemaName))
            .Select(name => Schema("relationship", name));
        var navigation = table.OneToMany.Select(relationship => (relationship.SchemaName, relationship.NavigationProperty))
            .Concat(table.ManyToOne.Select(relationship => (relationship.SchemaName, relationship.NavigationProperty)))
            .Concat(table.ManyToMany.Select(relationship => (relationship.SchemaName, relationship.NavigationProperty)))
            .Where(entry => entry.NavigationProperty is not null)
            .Select(entry => Schema($"navigation property of relationship \"{entry.SchemaName}\"", entry.NavigationProperty!));
        return new[] { Schema("table schema name", table.SchemaName), Schema("entity set name", table.EntitySetName) }
            .Concat(attributes)
            .Concat(keys)
            .Concat(relationships)
            .Concat(navigation);
    }

    private static IEnumerable<(string What, string Name, bool Logical)> ApiNames(CustomApiMetadata api) =>
        api.RequestParameters.Select(field => Schema($"request parameter of \"{api.UniqueName}\"", field.UniqueName))
            .Concat(api.ResponseProperties.Select(field => Schema($"response property of \"{api.UniqueName}\"", field.UniqueName)));
}
