// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Metadata;

/// <summary>
/// Optional metadata of the in-memory service. Tables that are not registered accept any column and value; a
/// registered table reports unknown columns and wrong value types with the fault Dataverse would return.
/// </summary>
public sealed class MetadataRegistry
{
    private readonly Dictionary<string, TableDefinition> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RelationshipDefinition> _relationships = new(StringComparer.Ordinal);

    /// <summary>When set, any table that is not registered is reported as unknown.</summary>
    public bool RequireRegisteredTables { get; set; }

    /// <summary>The registered tables by logical name.</summary>
    public IReadOnlyDictionary<string, TableDefinition> Tables => _tables;

    /// <summary>Registers a table (replacing an earlier registration with the same logical name).</summary>
    public MetadataRegistry AddTable(TableDefinition table)
    {
        _tables[table.LogicalName] = table;
        return this;
    }

    /// <summary>Registers a table described by a generated early-bound class.</summary>
    public MetadataRegistry AddTable<TEntity>()
        where TEntity : Entity, new()
    {
        return AddTable(TableDefinition.FromEarlyBound<TEntity>());
    }

    /// <summary>Registers a relationship for <c>Associate</c> and <c>Disassociate</c>.</summary>
    public MetadataRegistry AddRelationship(RelationshipDefinition relationship)
    {
        _relationships[relationship.SchemaName] = relationship;
        return this;
    }

    internal IEnumerable<RelationshipDefinition> Relationships => _relationships.Values;

    internal string PrimaryIdOf(string table)
    {
        return _tables.TryGetValue(table, out var definition) ? definition.PrimaryIdAttribute : table + "id";
    }

    internal bool Allows(string table, string attribute)
    {
        return !_tables.TryGetValue(table, out var definition) || definition.Attributes.ContainsKey(attribute);
    }

    /// <summary>The registered table; <see langword="null"/> when it is not registered and registration is optional.</summary>
    internal TableDefinition? Table(string table)
    {
        if (_tables.TryGetValue(table, out var definition))
        {
            return definition;
        }

        return RequireRegisteredTables ? throw Faults.UnknownTable(table) : null;
    }

    internal void ValidateWrite(Entity entity)
    {
        var table = Table(entity.LogicalName);
        foreach (var attribute in entity.Attributes)
        {
            table?.Validate(attribute.Key, attribute.Value);
        }
    }

    internal void ValidateColumns(string table, IEnumerable<string> attributes)
    {
        var definition = Table(table);
        foreach (var attribute in attributes)
        {
            definition?.RequireAttribute(attribute);
        }
    }

    internal RelationshipDefinition Relationship(string schemaName)
    {
        return _relationships.TryGetValue(schemaName, out var relationship)
            ? relationship
            : throw Faults.InvalidArgument(Faults.Format(
                "The relationship '{0}' is not registered. Register it with Metadata.AddRelationship(RelationshipDefinition.ManyToMany(...) or OneToMany(...)).", schemaName));
    }
}
