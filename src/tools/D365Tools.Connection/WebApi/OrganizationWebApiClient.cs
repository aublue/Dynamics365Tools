// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// An <see cref="IOrganizationServiceAsync2"/> over the Dataverse Web API, for servers the SDK service client cannot
/// reach (on-premises with Windows authentication). Every call becomes an organization request; each supported
/// request has a handler, other requests fail with <see cref="ConnectionErrorKeys.WebApiRequestUnsupported"/>.
/// Dataverse errors surface as <see cref="System.ServiceModel.FaultException{OrganizationServiceFault}"/> with the
/// original error code, like with the SDK client.
/// </summary>
internal sealed class OrganizationWebApiClient : IOrganizationServiceAsync2, IOrganizationService, IDisposable
{
    private readonly WebApiTransport _transport;
    private readonly WebApiSession _session;
    private readonly Dictionary<string, IRequestHandler> _handlers;

    /// <summary>Creates the client.</summary>
    /// <param name="transport">The transport; the client owns and disposes it.</param>
    public OrganizationWebApiClient(WebApiTransport transport)
    {
        _transport = transport;
        var catalog = new MetadataCatalog(transport);
        _session = new WebApiSession(transport, catalog, new EntityJsonWriter(catalog), this);
        _handlers = CreateHandlers().ToDictionary(handler => handler.RequestName, StringComparer.Ordinal);
    }

    /// <summary>Gets the transport the client sends through.</summary>
    internal WebApiTransport Transport => _session.Transport;

    /// <summary>Gets the names of the supported requests.</summary>
    public IReadOnlyCollection<string> SupportedRequests => _handlers.Keys;

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _handlers.TryGetValue(request.RequestName, out var handler)
            ? await handler.ExecuteAsync(request, _session, cancellationToken)
            : throw new D365Exception(ConnectionErrorKeys.WebApiRequestUnsupported, new TranslationArgument("request", request.RequestName));
    }

    /// <inheritdoc/>
    public async Task<Guid> CreateAsync(Entity entity, CancellationToken cancellationToken) =>
        ((CreateResponse)await ExecuteAsync(new CreateRequest { Target = entity }, cancellationToken)).id;

    /// <inheritdoc/>
    public async Task<Entity> CreateAndReturnAsync(Entity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var id = await CreateAsync(entity, cancellationToken);
        return await RetrieveAsync(entity.LogicalName, id, new ColumnSet(true), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Entity> RetrieveAsync(string entityName, Guid id, ColumnSet columnSet, CancellationToken cancellationToken) =>
        ((RetrieveResponse)await ExecuteAsync(new RetrieveRequest { Target = new EntityReference(entityName, id), ColumnSet = columnSet }, cancellationToken)).Entity;

    /// <inheritdoc/>
    public async Task<EntityCollection> RetrieveMultipleAsync(QueryBase query, CancellationToken cancellationToken) =>
        ((RetrieveMultipleResponse)await ExecuteAsync(new RetrieveMultipleRequest { Query = query }, cancellationToken)).EntityCollection;

    /// <inheritdoc/>
    public Task UpdateAsync(Entity entity, CancellationToken cancellationToken) =>
        ExecuteAsync(new UpdateRequest { Target = entity }, cancellationToken);

    /// <inheritdoc/>
    public Task DeleteAsync(string entityName, Guid id, CancellationToken cancellationToken) =>
        ExecuteAsync(new DeleteRequest { Target = new EntityReference(entityName, id) }, cancellationToken);

    /// <inheritdoc/>
    public Task AssociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities, CancellationToken cancellationToken) =>
        ExecuteAsync(new AssociateRequest { Target = new EntityReference(entityName, entityId), Relationship = relationship, RelatedEntities = relatedEntities }, cancellationToken);

    /// <inheritdoc/>
    public Task DisassociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities, CancellationToken cancellationToken) =>
        ExecuteAsync(new DisassociateRequest { Target = new EntityReference(entityName, entityId), Relationship = relationship, RelatedEntities = relatedEntities }, cancellationToken);

    /// <inheritdoc/>
    public Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request) => ExecuteAsync(request, CancellationToken.None);

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(Entity entity) => CreateAsync(entity, CancellationToken.None);

    /// <inheritdoc/>
    public Task<Entity> RetrieveAsync(string entityName, Guid id, ColumnSet columnSet) => RetrieveAsync(entityName, id, columnSet, CancellationToken.None);

    /// <inheritdoc/>
    public Task<EntityCollection> RetrieveMultipleAsync(QueryBase query) => RetrieveMultipleAsync(query, CancellationToken.None);

    /// <inheritdoc/>
    public Task UpdateAsync(Entity entity) => UpdateAsync(entity, CancellationToken.None);

    /// <inheritdoc/>
    public Task DeleteAsync(string entityName, Guid id) => DeleteAsync(entityName, id, CancellationToken.None);

    /// <inheritdoc/>
    public Task AssociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
        AssociateAsync(entityName, entityId, relationship, relatedEntities, CancellationToken.None);

    /// <inheritdoc/>
    public Task DisassociateAsync(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
        DisassociateAsync(entityName, entityId, relationship, relatedEntities, CancellationToken.None);

    /// <inheritdoc/>
    public OrganizationResponse Execute(OrganizationRequest request) => ExecuteAsync(request).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public Guid Create(Entity entity) => CreateAsync(entity).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => RetrieveAsync(entityName, id, columnSet).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public EntityCollection RetrieveMultiple(QueryBase query) => RetrieveMultipleAsync(query).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public void Update(Entity entity) => UpdateAsync(entity).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public void Delete(string entityName, Guid id) => DeleteAsync(entityName, id).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
        AssociateAsync(entityName, entityId, relationship, relatedEntities).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
        DisassociateAsync(entityName, entityId, relationship, relatedEntities).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public void Dispose() => _transport.Dispose();

    private static IEnumerable<IRequestHandler> CreateHandlers()
    {
        IWriteRequest[] writes = [new CreateWrite(), new UpdateWrite(), new DeleteWrite(), new AssociateWrite(), new DisassociateWrite(), new SetStateWrite()];
        return
        [
            .. writes.Select(write => new WriteHandler(write)),
            new ExecuteTransactionHandler(writes.ToDictionary(write => write.RequestName, StringComparer.Ordinal)),
            new ExecuteMultipleHandler(),
            new RetrieveHandler(),
            new RetrieveMultipleHandler(),
            new RetrieveEntityHandler(),
            MetadataMessages.RetrieveAllEntities(),
            MetadataMessages.RetrieveOptionSet(),
            MetadataMessages.RetrieveMetadataChanges(),
            MessageHandler<WhoAmIResponse>.Function("WhoAmI"),
            MessageHandler<RetrieveVersionResponse>.Function("RetrieveVersion"),
            MessageHandler<ExportSolutionResponse>.Action("ExportSolution"),
            MessageHandler<ImportSolutionResponse>.Action("ImportSolution"),
            MessageHandler<ImportSolutionAsyncResponse>.Action("ImportSolutionAsync"),
            MessageHandler<PublishXmlResponse>.Action("PublishXml"),
            MessageHandler<PublishAllXmlResponse>.Action("PublishAllXml"),
            new RetrieveAttributeHandler(),
            new UpdateAttributeHandler(),
            CustomizationMessages.UpdateOptionValue(),
            CustomizationMessages.RetrieveProvisionedLanguages(),
            CustomizationMessages.RetrieveEntityRibbon(),
            new RetrieveLocLabelsHandler(),
            new SetLocLabelsHandler(),
            MessageHandler<AddSolutionComponentResponse>.Action("AddSolutionComponent"),
        ];
    }
}
