// SPDX-License-Identifier: MIT

using D365Tools.Testing.Data.Metadata;
using D365Tools.Testing.Data.Query;
using D365Tools.Testing.Data.Storage;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.Testing.Data.Requests;

/// <summary>The data messages: create, retrieve, update, delete, upsert, query, associate and WhoAmI.</summary>
internal sealed class CoreMessageHandlers(RecordOperations records, QueryEngine queries, MetadataRegistry metadata, InMemoryServiceOptions options)
{
    public void Register(RequestDispatcher dispatcher)
    {
        dispatcher.AddBuiltIn("Create", request => Create(RequestDispatcher.As<CreateRequest>(request)));
        dispatcher.AddBuiltIn("Retrieve", request => Retrieve(RequestDispatcher.As<RetrieveRequest>(request)));
        dispatcher.AddBuiltIn("Update", request => Update(RequestDispatcher.As<UpdateRequest>(request)));
        dispatcher.AddBuiltIn("Delete", request => Delete(RequestDispatcher.As<DeleteRequest>(request)));
        dispatcher.AddBuiltIn("Upsert", request => Upsert(RequestDispatcher.As<UpsertRequest>(request)));
        dispatcher.AddBuiltIn("RetrieveMultiple", request => RetrieveMultiple(RequestDispatcher.As<RetrieveMultipleRequest>(request)));
        dispatcher.AddBuiltIn("Associate", request => Associate(RequestDispatcher.As<AssociateRequest>(request)));
        dispatcher.AddBuiltIn("Disassociate", request => Disassociate(RequestDispatcher.As<DisassociateRequest>(request)));
        dispatcher.AddBuiltIn("WhoAmI", _ => WhoAmI());
    }

    private CreateResponse Create(CreateRequest request)
    {
        var response = new CreateResponse();
        response.Results["id"] = records.Create(request.Target);
        return response;
    }

    private RetrieveResponse Retrieve(RetrieveRequest request)
    {
        if (request.RelatedEntitiesQuery?.Count > 0)
        {
            throw QuerySupport.NotSupported("RetrieveRequest.RelatedEntitiesQuery");
        }

        var response = new RetrieveResponse();
        response.Results["Entity"] = records.Retrieve(request.Target, request.ColumnSet);
        return response;
    }

    private UpdateResponse Update(UpdateRequest request)
    {
        records.Update(request.Target);
        return new UpdateResponse();
    }

    private DeleteResponse Delete(DeleteRequest request)
    {
        records.Delete(request.Target);
        return new DeleteResponse();
    }

    private UpsertResponse Upsert(UpsertRequest request)
    {
        var (created, target) = records.Upsert(request.Target);
        var response = new UpsertResponse();
        response.Results["RecordCreated"] = created;
        response.Results["Target"] = target;
        return response;
    }

    private RetrieveMultipleResponse RetrieveMultiple(RetrieveMultipleRequest request)
    {
        var response = new RetrieveMultipleResponse();
        response.Results["EntityCollection"] = queries.Run(request.Query);
        return response;
    }

    private AssociateResponse Associate(AssociateRequest request)
    {
        var relationship = metadata.Relationship(request.Relationship.SchemaName);
        foreach (var related in request.RelatedEntities)
        {
            relationship.Associate(records, request.Target, related);
        }

        return new AssociateResponse();
    }

    private DisassociateResponse Disassociate(DisassociateRequest request)
    {
        var relationship = metadata.Relationship(request.Relationship.SchemaName);
        foreach (var related in request.RelatedEntities)
        {
            relationship.Disassociate(records, request.Target, related);
        }

        return new DisassociateResponse();
    }

    private WhoAmIResponse WhoAmI()
    {
        var response = new WhoAmIResponse();
        response.Results["UserId"] = options.UserId;
        response.Results["BusinessUnitId"] = options.BusinessUnitId;
        response.Results["OrganizationId"] = options.OrganizationId;
        return response;
    }
}
