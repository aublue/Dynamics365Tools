// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>
/// Columns that a table refers to by name must exist: the primary key (a unique identifier), the primary name,
/// the columns of alternate keys and the lookup columns of many-to-one relationships.
/// </summary>
internal sealed class TableReferenceRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot) =>
        snapshot.Tables.SelectMany(table => Check(table)
            .Select(message => new Diagnostic(DiagnosticCodes.MetadataUnknownReference, message, SnapshotFiles.Of(snapshot, table))));

    private static IEnumerable<string> Check(TableMetadata table)
    {
        var attributes = table.Attributes.ToLookup(attribute => attribute.LogicalName);
        if (!attributes[table.PrimaryIdAttribute].Any(attribute => attribute.Type == AttributeType.UniqueIdentifier))
        {
            yield return $"The primary id attribute \"{table.PrimaryIdAttribute}\" must be an attribute of type uniqueIdentifier.";
        }

        if (table.PrimaryNameAttribute is { } primaryName && !attributes.Contains(primaryName))
        {
            yield return $"The primary name attribute \"{primaryName}\" is not an attribute of the table.";
        }

        var references = table.Keys
            .SelectMany(key => key.Attributes.Select(attribute => (What: $"key \"{key.LogicalName}\"", Attribute: attribute)))
            .Concat(table.ManyToOne.Select(relationship => (What: $"relationship \"{relationship.SchemaName}\"", Attribute: relationship.ReferencingAttribute)));
        foreach (var (what, attribute) in references.Where(reference => !attributes.Contains(reference.Attribute)))
        {
            yield return $"The {what} uses the attribute \"{attribute}\", which the table does not have.";
        }
    }
}
