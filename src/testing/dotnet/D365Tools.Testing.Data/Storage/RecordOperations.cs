// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data.Metadata;
using D365Tools.Testing.Data.Query;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Storage;

/// <summary>Create, retrieve, update, delete and upsert of single rows, with the checks Dataverse makes.</summary>
internal sealed class RecordOperations(RowStore store, MetadataRegistry metadata, InMemoryServiceOptions options, ServiceDiagnostics diagnostics)
{
    public RowStore Store => store;

    public Guid Create(Entity entity)
    {
        metadata.ValidateWrite(entity);
        var id = IdOf(entity);
        id = id == Guid.Empty ? Guid.NewGuid() : id;
        if (store.Find(entity.LogicalName, id) is not null)
        {
            throw Faults.DuplicateRecord(entity.LogicalName, id);
        }

        var row = RowCopy.Clone(entity);
        row.Id = id;
        row[metadata.PrimaryIdOf(entity.LogicalName)] = id;
        ApplyCreateDefaults(row);
        EnsureUniqueKeys(row);
        store.Insert(row);
        return id;
    }

    public Entity Retrieve(EntityReference target, ColumnSet? columns)
    {
        var row = Require(target);
        var columnSet = columns ?? new ColumnSet();
        metadata.ValidateColumns(row.LogicalName, columnSet.Columns);
        WarnAllColumns("Retrieve", row.LogicalName, columnSet);
        return Projection.Project(row, columnSet, metadata.PrimaryIdOf(row.LogicalName));
    }

    public void Update(Entity entity)
    {
        var existing = Require(entity.LogicalName, ResolveId(entity.LogicalName, IdOf(entity), entity.KeyAttributes));
        metadata.ValidateWrite(entity);
        var merged = RowCopy.Clone(existing);
        foreach (var attribute in entity.Attributes)
        {
            merged[attribute.Key] = RowCopy.Value(attribute.Value);
        }

        merged[metadata.PrimaryIdOf(merged.LogicalName)] = merged.Id;
        SetDefault(merged, "modifiedon", options.UtcNow(), overwrite: true);
        SetDefault(merged, "modifiedby", new EntityReference("systemuser", options.UserId), overwrite: true);
        EnsureUniqueKeys(merged);
        store.Replace(merged);
    }

    public void Delete(EntityReference target)
    {
        var row = Require(target);
        store.Remove(row.LogicalName, row.Id);
        foreach (var relationship in metadata.Relationships)
        {
            relationship.OnDelete(store, row.LogicalName, row.Id);
        }
    }

    public (bool Created, EntityReference Target) Upsert(Entity entity)
    {
        var existing = FindExisting(entity);
        if (existing is null)
        {
            var row = RowCopy.Clone(entity);
            foreach (var key in entity.KeyAttributes)
            {
                row[key.Key] = RowCopy.Value(key.Value);
            }

            return (true, new EntityReference(entity.LogicalName, Create(row)));
        }

        Update(entity);
        return (false, new EntityReference(entity.LogicalName, existing.Id));
    }

    public Entity Require(EntityReference target)
    {
        return Require(target.LogicalName, ResolveId(target.LogicalName, target.Id, target.KeyAttributes));
    }

    public void SetLookup(EntityReference row, string attribute, EntityReference? value)
    {
        var change = new Entity(row.LogicalName, row.Id);
        change[attribute] = value;
        Update(change);
    }

    private Entity Require(string table, Guid id)
    {
        metadata.Table(table);
        return store.Find(table, id) ?? throw Faults.NotFound(table, id);
    }

    private Guid IdOf(Entity entity)
    {
        return entity.Id != Guid.Empty ? entity.Id : entity.GetAttributeValue<Guid>(metadata.PrimaryIdOf(entity.LogicalName));
    }

    private Guid ResolveId(string table, Guid id, KeyAttributeCollection keys)
    {
        if (id != Guid.Empty)
        {
            return id;
        }

        if (keys.Count == 0)
        {
            throw Faults.InvalidArgument(Faults.Format("An id or an alternate key is required to identify a row of '{0}'.", table));
        }

        return (FindByKeys(table, keys) ?? throw Faults.NotFoundByKey(table, keys)).Id;
    }

    private Entity? FindExisting(Entity entity)
    {
        var id = IdOf(entity);
        return id != Guid.Empty ? store.Find(entity.LogicalName, id) : FindByKeys(entity.LogicalName, entity.KeyAttributes);
    }

    private Entity? FindByKeys(string table, KeyAttributeCollection keys)
    {
        return keys.Count == 0
            ? null
            : store.Rows(table).FirstOrDefault(row => keys.All(key => ValueComparer.AreEqual(row.GetAttributeValue<object>(key.Key), key.Value)));
    }

    private void ApplyCreateDefaults(Entity row)
    {
        var now = options.UtcNow();
        var user = new EntityReference("systemuser", options.UserId);
        SetDefault(row, "createdon", now, overwrite: true);
        SetDefault(row, "modifiedon", now, overwrite: true);
        SetDefault(row, "createdby", user, overwrite: true);
        SetDefault(row, "modifiedby", user, overwrite: true);
        SetDefault(row, "ownerid", user, overwrite: false);
        SetDefault(row, "statecode", new OptionSetValue(0), overwrite: false);
        SetDefault(row, "statuscode", new OptionSetValue(1), overwrite: false);
    }

    private void SetDefault(Entity row, string attribute, object value, bool overwrite)
    {
        if (metadata.Allows(row.LogicalName, attribute) && (overwrite || row.GetAttributeValue<object>(attribute) is null))
        {
            row[attribute] = value;
        }
    }

    private void EnsureUniqueKeys(Entity row)
    {
        var table = metadata.Table(row.LogicalName);
        foreach (var key in table?.AlternateKeys ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            if (store.Rows(row.LogicalName).Any(other => other.Id != row.Id && SameKey(row, other, key.Value)))
            {
                throw Faults.DuplicateKey(row.LogicalName, key.Key);
            }
        }
    }

    private static bool SameKey(Entity row, Entity other, IReadOnlyList<string> attributes)
    {
        return attributes.All(attribute =>
            row.GetAttributeValue<object>(attribute) is { } value && ValueComparer.AreEqual(other.GetAttributeValue<object>(attribute), value));
    }

    private void WarnAllColumns(string operation, string table, ColumnSet columns)
    {
        if (columns.AllColumns)
        {
            diagnostics.Warn(Faults.Format("{0} of '{1}' requests all columns; request only the columns you need.", operation, table));
        }
    }
}
