// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>
/// Type-specific details must be present: lookups need targets, choice columns need either a known global
/// choice or local options, alternate keys need columns, and no choice may be empty.
/// </summary>
internal sealed class AttributeShapeRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot)
    {
        var global = new HashSet<string>(snapshot.OptionSets.Select(optionSet => optionSet.Name), StringComparer.Ordinal);
        var tables = snapshot.Tables.SelectMany(table => table.Attributes
            .SelectMany(attribute => Check(attribute, global))
            .Concat(table.Keys.Where(key => key.Attributes.Count == 0).Select(key => $"The key \"{key.LogicalName}\" has no attributes."))
            .Select(message => new Diagnostic(DiagnosticCodes.MetadataInvalidAttribute, message, SnapshotFiles.Of(snapshot, table))));
        var empty = snapshot.OptionSets
            .Where(optionSet => optionSet.Options.Count == 0)
            .Select(optionSet => new Diagnostic(
                DiagnosticCodes.MetadataInvalidAttribute,
                $"The option set \"{optionSet.Name}\" has no options.",
                SnapshotFiles.OptionSets(snapshot)));
        return tables.Concat(empty);
    }

    private static IEnumerable<string> Check(AttributeMetadata attribute, HashSet<string> global)
    {
        if (AttributeKinds.IsLookup(attribute.Type) && attribute.Targets is not { Count: > 0 })
        {
            yield return $"The attribute \"{attribute.LogicalName}\" is a lookup and needs at least one target table.";
        }

        if (!AttributeKinds.IsChoice(attribute.Type))
        {
            yield break;
        }

        if (attribute.OptionSet is null == attribute.Options is null)
        {
            yield return $"The attribute \"{attribute.LogicalName}\" is a choice and needs either \"optionSet\" or \"options\".";
        }
        else if (attribute.OptionSet is { } name && !global.Contains(name))
        {
            yield return $"The attribute \"{attribute.LogicalName}\" uses the option set \"{name}\", which the snapshot does not have.";
        }
        else if (attribute.Options is { Count: 0 })
        {
            yield return $"The attribute \"{attribute.LogicalName}\" has no options.";
        }
    }
}

/// <summary>Groups of column types that share behavior.</summary>
public static class AttributeKinds
{
    /// <summary>Checks whether a column holds a reference to a row.</summary>
    /// <param name="type">The column type.</param>
    /// <returns><see langword="true"/> for lookup, customer and owner columns.</returns>
    public static bool IsLookup(AttributeType type) =>
        type is AttributeType.Lookup or AttributeType.Customer or AttributeType.Owner;

    /// <summary>Checks whether a column holds one or more options of a choice.</summary>
    /// <param name="type">The column type.</param>
    /// <returns><see langword="true"/> for choice, choices, status and status reason columns.</returns>
    public static bool IsChoice(AttributeType type) =>
        type is AttributeType.Picklist or AttributeType.State or AttributeType.Status or AttributeType.MultiSelect;
}
