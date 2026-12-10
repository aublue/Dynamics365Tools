// SPDX-License-Identifier: MIT

#if NET
using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Testing.Data.Storage;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data;

/// <summary>The asynchronous service interfaces of the Dataverse client; each call behaves like its synchronous counterpart.</summary>
public sealed partial class InMemoryOrganizationService : IOrganizationServiceAsync2
{
    /// <inheritdoc />
    public Task<Guid> CreateAsync(Entity entity, CancellationToken cancellationToken)
    {
        return Run(() => Create(entity), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Entity> CreateAndReturnAsync(Entity entity, CancellationToken cancellationToken)
    {
        return Run(() => RowCopy.Clone(_store.Find(entity.LogicalName, Create(entity))!), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Entity> RetrieveAsync(string entityName, Guid id, ColumnSet columnSet, CancellationToken cancellationToken)
    {
        return Run(() => Retrieve(entityName, id, columnSet), cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateAsync(Entity entity, CancellationToken cancellationToken)
    {
        return Run(() => Update(entity), cancellationToken);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string entityName, Guid id, CancellationToken cancellationToken)
    {
        return Run(() => Delete(entityName, id), cancellationToken);
    }

    /// <inheritdoc />
    public Task AssociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities, CancellationToken cancellationToken)
    {
        return Run(() => Associate(entityName, entityId, relationship, relatedEntities), cancellationToken);
    }

    /// <inheritdoc />
    public Task DisassociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities, CancellationToken cancellationToken)
    {
        return Run(() => Disassociate(entityName, entityId, relationship, relatedEntities), cancellationToken);
    }

    /// <inheritdoc />
    public Task<EntityCollection> RetrieveMultipleAsync(QueryBase query, CancellationToken cancellationToken)
    {
        return Run(() => RetrieveMultiple(query), cancellationToken);
    }

    /// <inheritdoc />
    public Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, CancellationToken cancellationToken)
    {
        return Run(() => Execute(request), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Guid> CreateAsync(Entity entity)
    {
        return CreateAsync(entity, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task<Entity> RetrieveAsync(string entityName, Guid id, ColumnSet columnSet)
    {
        return RetrieveAsync(entityName, id, columnSet, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task UpdateAsync(Entity entity)
    {
        return UpdateAsync(entity, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string entityName, Guid id)
    {
        return DeleteAsync(entityName, id, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task AssociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
    {
        return AssociateAsync(entityName, entityId, relationship, relatedEntities, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task DisassociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
    {
        return DisassociateAsync(entityName, entityId, relationship, relatedEntities, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task<EntityCollection> RetrieveMultipleAsync(QueryBase query)
    {
        return RetrieveMultipleAsync(query, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request)
    {
        return ExecuteAsync(request, CancellationToken.None);
    }

    private static Task<object?> Run(Action operation, CancellationToken cancellationToken)
    {
        return Run<object?>(
            () =>
            {
                operation();
                return null;
            },
            cancellationToken);
    }

    /// <summary>Runs synchronously; failures and cancellation are reported through the task, like a real async call.</summary>
    private static Task<T> Run<T>(Func<T> operation, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        try
        {
            return Task.FromResult(operation());
        }
        catch (Exception exception)
        {
            return Task.FromException<T>(exception);
        }
    }
}
#endif
