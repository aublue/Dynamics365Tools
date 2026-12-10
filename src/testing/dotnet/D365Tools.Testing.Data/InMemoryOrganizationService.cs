// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data.Metadata;
using D365Tools.Testing.Data.Query;
using D365Tools.Testing.Data.Requests;
using D365Tools.Testing.Data.Storage;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data;

/// <summary>
/// An <see cref="IOrganizationService"/> that keeps rows in memory, for unit tests without a Dataverse environment.
/// Every service call is recorded in <see cref="Diagnostics"/> as one roundtrip; <see cref="Seed"/> and
/// <see cref="Rows"/> arrange and inspect data without counting.
/// </summary>
public sealed partial class InMemoryOrganizationService : IOrganizationService
{
    private readonly RowStore _store = new();
    private readonly RecordOperations _records;
    private readonly RequestDispatcher _dispatcher = new();

    /// <summary>Creates a service with a new random user, business unit and organization and the system clock.</summary>
    public InMemoryOrganizationService()
        : this(new InMemoryServiceOptions())
    {
    }

    /// <summary>Creates a service with the given identity and clock.</summary>
    public InMemoryOrganizationService(InMemoryServiceOptions options)
    {
        Options = options;
        _records = new RecordOperations(_store, Metadata, options, Diagnostics);
        new CoreMessageHandlers(_records, new QueryEngine(_store, Metadata, Diagnostics), Metadata, options).Register(_dispatcher);
        new BatchMessageHandlers(_dispatcher, _store).Register();
    }

    /// <summary>Identity and clock of the simulated environment.</summary>
    public InMemoryServiceOptions Options { get; }

    /// <summary>Optional table and relationship metadata.</summary>
    public MetadataRegistry Metadata { get; } = new();

    /// <summary>Roundtrips, recorded requests and warnings.</summary>
    public ServiceDiagnostics Diagnostics { get; } = new();

    /// <summary>Adds rows as test data, with the same defaults and checks as <c>Create</c>, but without counting roundtrips.</summary>
    public void Seed(params Entity[] rows)
    {
        foreach (var row in rows)
        {
            _records.Create(row);
        }
    }

    /// <summary>Copies of all rows of a table, in creation order, without counting a roundtrip.</summary>
    public IReadOnlyList<Entity> Rows(string logicalName)
    {
        return _store.Rows(logicalName).Select(RowCopy.Clone).ToList();
    }

    /// <summary>Copies of all rows of an early-bound table, in creation order, without counting a roundtrip.</summary>
    public IReadOnlyList<TEntity> Rows<TEntity>()
        where TEntity : Entity, new()
    {
        return Rows(new TEntity().LogicalName).Select(row => row.ToEntity<TEntity>()).ToList();
    }

    /// <summary>Handles requests with the given name, for example a Custom API; takes precedence over built-in messages.</summary>
    public void RegisterRequestHandler(string requestName, Func<OrganizationRequest, OrganizationResponse> handler)
    {
        _dispatcher.AddCustom(requestName, handler);
    }

    /// <summary>Handles an early-bound request type; late-bound requests with the same name are converted to it.</summary>
    public void RegisterRequestHandler<TRequest>(Func<TRequest, OrganizationResponse> handler)
        where TRequest : OrganizationRequest, new()
    {
        RegisterRequestHandler(new TRequest().RequestName, request => handler(RequestDispatcher.As<TRequest>(request)));
    }

    /// <inheritdoc />
    public Guid Create(Entity entity)
    {
        return ((CreateResponse)Execute(new CreateRequest { Target = entity })).id;
    }

    /// <inheritdoc />
    public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet)
    {
        var request = new RetrieveRequest { Target = new EntityReference(entityName, id), ColumnSet = columnSet };
        return ((RetrieveResponse)Execute(request)).Entity;
    }

    /// <inheritdoc />
    public void Update(Entity entity)
    {
        Execute(new UpdateRequest { Target = entity });
    }

    /// <inheritdoc />
    public void Delete(string entityName, Guid id)
    {
        Execute(new DeleteRequest { Target = new EntityReference(entityName, id) });
    }

    /// <inheritdoc />
    public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
    {
        Execute(new AssociateRequest { Target = new EntityReference(entityName, entityId), Relationship = relationship, RelatedEntities = relatedEntities });
    }

    /// <inheritdoc />
    public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
    {
        Execute(new DisassociateRequest { Target = new EntityReference(entityName, entityId), Relationship = relationship, RelatedEntities = relatedEntities });
    }

    /// <inheritdoc />
    public EntityCollection RetrieveMultiple(QueryBase query)
    {
        return ((RetrieveMultipleResponse)Execute(new RetrieveMultipleRequest { Query = query })).EntityCollection;
    }

    /// <inheritdoc />
    public OrganizationResponse Execute(OrganizationRequest request)
    {
        Diagnostics.Record(request);
        return _dispatcher.Dispatch(request);
    }
}
