// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data.Storage;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Metadata;

/// <summary>A relationship that <c>Associate</c> and <c>Disassociate</c> can use.</summary>
public abstract class RelationshipDefinition
{
    private protected RelationshipDefinition(string schemaName)
    {
        SchemaName = schemaName;
    }

    /// <summary>The schema name used in <see cref="Relationship"/>.</summary>
    public string SchemaName { get; }

    /// <summary>
    /// A many-to-many relationship. Associations are rows of the intersect table, with the ids of both rows in the
    /// given intersect columns; they can be queried with link entities like in Dataverse.
    /// </summary>
    public static RelationshipDefinition ManyToMany(
        string schemaName, string intersectTable, string table1, string table1IntersectAttribute, string table2, string table2IntersectAttribute)
    {
        return new ManyToManyRelationship(schemaName, intersectTable, new IntersectSide(table1, table1IntersectAttribute), new IntersectSide(table2, table2IntersectAttribute));
    }

    /// <summary>A one-to-many relationship: associating sets the lookup column of the referencing rows.</summary>
    public static RelationshipDefinition OneToMany(string schemaName, string referencedTable, string referencingTable, string lookupAttribute)
    {
        return new OneToManyRelationship(schemaName, referencedTable, referencingTable, lookupAttribute);
    }

    internal abstract void Associate(RecordOperations records, EntityReference target, EntityReference related);

    internal abstract void Disassociate(RecordOperations records, EntityReference target, EntityReference related);

    internal virtual void OnDelete(RowStore store, string table, Guid id)
    {
    }

    private sealed record IntersectSide(string Table, string Attribute);

    private sealed class ManyToManyRelationship(string schemaName, string intersectTable, IntersectSide first, IntersectSide second)
        : RelationshipDefinition(schemaName)
    {
        internal override void Associate(RecordOperations records, EntityReference target, EntityReference related)
        {
            var (firstId, secondId) = Orient(records, target, related);
            if (Links(records.Store, firstId, secondId).Any())
            {
                throw Faults.Create(DataverseErrorCodes.DuplicateRecord, Faults.Format(
                    "Cannot insert duplicate key. The rows are already associated through '{0}'.", SchemaName));
            }

            var link = new Entity(intersectTable, Guid.NewGuid());
            link[intersectTable + "id"] = link.Id;
            link[first.Attribute] = firstId;
            link[second.Attribute] = secondId;
            records.Store.Insert(link);
        }

        internal override void Disassociate(RecordOperations records, EntityReference target, EntityReference related)
        {
            var (firstId, secondId) = Orient(records, target, related);
            foreach (var link in Links(records.Store, firstId, secondId))
            {
                records.Store.Remove(intersectTable, link.Id);
            }
        }

        internal override void OnDelete(RowStore store, string table, Guid id)
        {
            var stale = store.Rows(intersectTable).Where(link => Refers(first, link, table, id) || Refers(second, link, table, id));
            foreach (var link in stale)
            {
                store.Remove(intersectTable, link.Id);
            }
        }

        private static bool Refers(IntersectSide side, Entity link, string table, Guid id)
        {
            return side.Table == table && link.GetAttributeValue<Guid>(side.Attribute) == id;
        }

        private (Guid First, Guid Second) Orient(RecordOperations records, EntityReference target, EntityReference related)
        {
            records.Require(target);
            records.Require(related);
            if (target.LogicalName == first.Table && related.LogicalName == second.Table)
            {
                return (target.Id, related.Id);
            }

            if (target.LogicalName == second.Table && related.LogicalName == first.Table)
            {
                return (related.Id, target.Id);
            }

            throw Faults.InvalidArgument(Faults.Format(
                "The relationship '{0}' does not connect '{1}' and '{2}'.", SchemaName, target.LogicalName, related.LogicalName));
        }

        private IEnumerable<Entity> Links(RowStore store, Guid firstId, Guid secondId)
        {
            return store.Rows(intersectTable).Where(link =>
                link.GetAttributeValue<Guid>(first.Attribute) == firstId && link.GetAttributeValue<Guid>(second.Attribute) == secondId);
        }
    }

    private sealed class OneToManyRelationship(string schemaName, string referencedTable, string referencingTable, string lookupAttribute)
        : RelationshipDefinition(schemaName)
    {
        internal override void Associate(RecordOperations records, EntityReference target, EntityReference related)
        {
            var (referenced, referencing) = Orient(target, related);
            records.Require(referenced);
            records.SetLookup(referencing, lookupAttribute, new EntityReference(referenced.LogicalName, referenced.Id));
        }

        internal override void Disassociate(RecordOperations records, EntityReference target, EntityReference related)
        {
            var (_, referencing) = Orient(target, related);
            records.SetLookup(referencing, lookupAttribute, null);
        }

        private (EntityReference Referenced, EntityReference Referencing) Orient(EntityReference target, EntityReference related)
        {
            if (target.LogicalName == referencedTable && related.LogicalName == referencingTable)
            {
                return (target, related);
            }

            if (target.LogicalName == referencingTable && related.LogicalName == referencedTable)
            {
                return (related, target);
            }

            throw Faults.InvalidArgument(Faults.Format(
                "The relationship '{0}' does not connect '{1}' and '{2}'.", SchemaName, target.LogicalName, related.LogicalName));
        }
    }
}
