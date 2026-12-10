// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Metadata from the environment. The index is one <c>RetrieveMetadataChanges</c> call that asks only for names,
/// display names and column types; with the version stamp of a previous index it asks only for what changed since
/// (deleted tables and columns included) and falls back to a full load when the stamp has expired. A table
/// description is one <c>RetrieveEntity</c> call, a global choice one <c>RetrieveOptionSet</c> call.
/// Live behaviour is unverified: it is tested against substituted responses only.
/// </summary>
internal sealed class LiveMetadataSource : IMetadataSource
{
    /// <summary>Fault code when the client version stamp is too old for a delta.</summary>
    public const int ExpiredVersionStamp = unchecked((int)0x80044352);

    /// <summary>Fault code when a requested metadata item does not exist.</summary>
    public const int DoesNotExist = unchecked((int)0x80040217);

    private const DeletedMetadataFilters Deletions = DeletedMetadataFilters.Entity | DeletedMetadataFilters.Attribute;

    public async Task<IndexLoad> LoadIndexAsync(IDataverseReader reader, MetadataIndex? previous, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (previous?.VersionStamp is { } stamp)
        {
            try
            {
                var delta = await reader.RetrieveMetadataChangesAsync(IndexRequest(stamp), cancellationToken);
                return ApplyDelta(previous, delta);
            }
            catch (Exception exception) when (FaultCode(exception) == ExpiredVersionStamp)
            {
                // The stamp is too old for a delta: load everything again.
            }
        }

        var response = await reader.RetrieveMetadataChangesAsync(IndexRequest(null), cancellationToken);
        var tables = Entities(response).Select(LiveMetadataMapper.Table);
        return new IndexLoad(new MetadataIndex(tables, Stamp(response)), null);
    }

    public async Task<TableInfo> LoadTableAsync(IDataverseReader reader, string table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var request = new RetrieveEntityRequest
        {
            LogicalName = table,
            EntityFilters = EntityFilters.Entity | EntityFilters.Attributes | EntityFilters.Relationships,
        };
        var response = await reader.RetrieveEntityAsync(request, cancellationToken);
        return LiveMetadataMapper.Table((EntityMetadata)response.Results[nameof(RetrieveEntityResponse.EntityMetadata)]);
    }

    public async Task<ChoiceSetInfo?> LoadChoiceSetAsync(IDataverseReader reader, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            var response = await reader.RetrieveOptionSetAsync(new RetrieveOptionSetRequest { Name = name }, cancellationToken);
            return response.Results[nameof(RetrieveOptionSetResponse.OptionSetMetadata)] is OptionSetMetadata optionSet
                ? LiveMetadataMapper.ChoiceSet(optionSet)
                : null;
        }
        catch (Exception exception) when (FaultCode(exception) == DoesNotExist)
        {
            return null;
        }
    }

    /// <summary>The fault code of a Dataverse fault, or null for other exceptions.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The code.</returns>
    internal static int? FaultCode(Exception exception) => exception switch
    {
        FaultException<OrganizationServiceFault> fault => fault.Detail?.ErrorCode,
        Microsoft.PowerPlatform.Dataverse.Client.Utils.DataverseOperationException operation => operation.HResult,
        _ => null,
    };

    internal static RetrieveMetadataChangesRequest IndexRequest(string? stamp) => new()
    {
        Query = new EntityQueryExpression
        {
            Properties = new MetadataPropertiesExpression(
                nameof(EntityMetadata.LogicalName),
                nameof(EntityMetadata.DisplayName),
                nameof(EntityMetadata.EntitySetName),
                nameof(EntityMetadata.PrimaryIdAttribute),
                nameof(EntityMetadata.PrimaryNameAttribute),
                nameof(EntityMetadata.Attributes)),
            AttributeQuery = new AttributeQueryExpression
            {
                Properties = new MetadataPropertiesExpression(
                    nameof(AttributeMetadata.LogicalName),
                    nameof(AttributeMetadata.DisplayName),
                    nameof(AttributeMetadata.AttributeType),
                    nameof(AttributeMetadata.AttributeTypeName),
                    nameof(AttributeMetadata.AttributeOf)),
            },
        },
        ClientVersionStamp = stamp,
        DeletedMetadataFilters = Deletions,
    };

    private static IndexLoad ApplyDelta(MetadataIndex previous, OrganizationResponse delta)
    {
        var tables = previous.Tables.ToDictionary(table => table.Name, StringComparer.OrdinalIgnoreCase);
        var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var update in Entities(delta).Select(LiveMetadataMapper.Table))
        {
            tables[update.Name] = tables.TryGetValue(update.Name, out var existing) ? Merge(existing, update) : update;
            changed.Add(update.Name);
        }

        var deleted = delta.Results.TryGetValue(nameof(RetrieveMetadataChangesResponse.DeletedMetadata), out var value)
            ? value as DeletedMetadataCollection
            : null;
        RemoveTables(tables, Ids(deleted, DeletedMetadataFilters.Entity), changed);
        RemoveColumns(tables, Ids(deleted, DeletedMetadataFilters.Attribute), changed);
        return new IndexLoad(new MetadataIndex(tables.Values, Stamp(delta)), changed);
    }

    private static TableInfo Merge(TableInfo existing, TableInfo update)
    {
        var columns = existing.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var column in update.Columns)
        {
            columns[column.Name] = column;
        }

        return existing with
        {
            DisplayName = update.DisplayName ?? existing.DisplayName,
            EntitySet = update.EntitySet ?? existing.EntitySet,
            PrimaryId = update.PrimaryId ?? existing.PrimaryId,
            PrimaryName = update.PrimaryName ?? existing.PrimaryName,
            Columns = [.. columns.Values.OrderBy(column => column.Name, StringComparer.Ordinal)],
            Id = update.Id ?? existing.Id,
        };
    }

    private static void RemoveTables(Dictionary<string, TableInfo> tables, HashSet<Guid> ids, HashSet<string> changed)
    {
        foreach (var table in tables.Values.Where(table => table.Id is { } id && ids.Contains(id)).ToList())
        {
            tables.Remove(table.Name);
            changed.Add(table.Name);
        }
    }

    private static void RemoveColumns(Dictionary<string, TableInfo> tables, HashSet<Guid> ids, HashSet<string> changed)
    {
        foreach (var table in tables.Values.Where(table => table.Columns.Any(column => IsIn(column, ids))).ToList())
        {
            tables[table.Name] = table with { Columns = [.. table.Columns.Where(column => !IsIn(column, ids))] };
            changed.Add(table.Name);
        }
    }

    private static bool IsIn(ColumnInfo column, HashSet<Guid> ids) => column.Id is { } id && ids.Contains(id);

    private static HashSet<Guid> Ids(DeletedMetadataCollection? deleted, DeletedMetadataFilters filter) =>
        deleted is not null && deleted.TryGetValue(filter, out var ids) ? [.. ids] : [];

    private static IEnumerable<EntityMetadata> Entities(OrganizationResponse response) =>
        response.Results.TryGetValue(nameof(RetrieveMetadataChangesResponse.EntityMetadata), out var value) && value is IEnumerable<EntityMetadata> entities
            ? entities
            : [];

    private static string? Stamp(OrganizationResponse response) =>
        response.Results.TryGetValue(nameof(RetrieveMetadataChangesResponse.ServerVersionStamp), out var value) ? value as string : null;
}
