// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using System.ServiceModel;
using Acme.Model;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class ExecuteTests
{
    [TestMethod]
    public void WhoAmI_ReturnsConfiguredIdentity()
    {
        var response = (WhoAmIResponse)NewService().Execute(new WhoAmIRequest());

        Assert.AreEqual(UserId, response.UserId);
        Assert.AreEqual(new Guid("22222222-2222-2222-2222-222222222222"), response.BusinessUnitId);
        Assert.AreEqual(new Guid("33333333-3333-3333-3333-333333333333"), response.OrganizationId);
    }

    [TestMethod]
    public void TypedRequests_Work()
    {
        var service = NewService();

        var id = ((CreateResponse)service.Execute(new CreateRequest { Target = NewAccount("A") })).id;
        service.Execute(new UpdateRequest { Target = new Account { Id = id, Name = "B" } });
        var retrieved = ((RetrieveResponse)service.Execute(new RetrieveRequest
        {
            Target = new EntityReference(Account.EntityLogicalName, id),
            ColumnSet = new ColumnSet(Account.Fields.Name),
        })).Entity.ToEntity<Account>();
        var all = ((RetrieveMultipleResponse)service.Execute(new RetrieveMultipleRequest { Query = new QueryExpression(Account.EntityLogicalName) })).EntityCollection;
        service.Execute(new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, id) });

        Assert.AreEqual("B", retrieved.Name);
        Assert.HasCount(1, all.Entities);
        Assert.IsEmpty(service.Rows<Account>());
    }

    [TestMethod]
    public void LateBoundRequest_IsConvertedToTypedHandler()
    {
        var service = NewService();
        var request = new OrganizationRequest("Create");
        request.Parameters["Target"] = NewAccount("A");

        var response = service.Execute(request);

        Assert.AreEqual(service.Rows<Account>().Single().Id, response.Results["id"]);
    }

    [TestMethod]
    public void RetrieveWithRelatedEntitiesQuery_IsNotSupported()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);
        var request = new RetrieveRequest { Target = account.ToEntityReference(), ColumnSet = new ColumnSet() };
        request.RelatedEntitiesQuery = new RelationshipQueryCollection { { new Relationship("x"), new QueryExpression(Contact.EntityLogicalName) } };

        var exception = Assert.ThrowsExactly<NotSupportedException>(() => service.Execute(request));

        StringAssert.StartsWith(exception.Message, "RetrieveRequest.RelatedEntitiesQuery is not supported");
        Assert.IsNotNull(service.Execute(new RetrieveRequest { Target = account.ToEntityReference(), ColumnSet = new ColumnSet(), RelatedEntitiesQuery = new RelationshipQueryCollection() }));
    }

    [TestMethod]
    public void UnsupportedRequest_NamesRequestAndSupportedMessages()
    {
        var service = NewService();
        service.RegisterRequestHandler("zz_Custom", _ => new OrganizationResponse());

        var exception = Assert.ThrowsExactly<NotSupportedException>(() => service.Execute(new OrganizationRequest("acme_Unknown")));

        Assert.AreEqual(
            "The request 'acme_Unknown' is not supported by the in-memory organization service. Supported: Associate, Create, Delete, Disassociate, ExecuteMultiple, ExecuteTransaction, Retrieve, RetrieveMultiple, Update, Upsert, WhoAmI, zz_Custom. Register a handler for other messages (for example Custom APIs) with RegisterRequestHandler.",
            exception.Message);
    }

    [TestMethod]
    public void CustomHandler_ForEarlyBoundRequest_ReceivesTypedRequest()
    {
        var service = NewService();
        service.RegisterRequestHandler<Acme_CalculateScoreRequest>(request =>
        {
            var response = new Acme_CalculateScoreResponse();
            response.Results[Acme_CalculateScoreResponse.ResultNames.Score] = request.Weight * 2;
            return response;
        });
        var lateBound = new OrganizationRequest(Acme_CalculateScoreRequest.MessageName);
        lateBound.Parameters[Acme_CalculateScoreRequest.ParameterNames.Weight] = 4m;

        var typed = (Acme_CalculateScoreResponse)service.Execute(new Acme_CalculateScoreRequest { Weight = 1.5m });
        var converted = service.Execute(lateBound);

        Assert.AreEqual(3m, typed.Score);
        Assert.AreEqual(8m, converted.Results[Acme_CalculateScoreResponse.ResultNames.Score]);
        Assert.AreEqual(2, service.Diagnostics.RoundtripsOf<Acme_CalculateScoreRequest>());
    }

    [TestMethod]
    public void CustomHandler_OverridesBuiltInMessage()
    {
        var service = NewService();
        var fixedId = Guid.NewGuid();
        service.RegisterRequestHandler("Create", _ =>
        {
            var response = new CreateResponse();
            response.Results["id"] = fixedId;
            return response;
        });

        Assert.AreEqual(fixedId, service.Create(NewAccount("A")));
        Assert.IsEmpty(service.Rows<Account>());
    }

    [TestMethod]
    public void ExecuteMultiple_ReturnResponses_RunsAllAndCountsOneRoundtrip()
    {
        var service = NewService();
        var request = Multiple(continueOnError: false, returnResponses: true, new CreateRequest { Target = NewAccount("A") }, new CreateRequest { Target = NewAccount("B") });

        var response = (ExecuteMultipleResponse)service.Execute(request);

        Assert.IsFalse(response.IsFaulted);
        Assert.HasCount(2, response.Responses);
        Assert.AreEqual(1, response.Responses[1].RequestIndex);
        Assert.IsInstanceOfType<CreateResponse>(response.Responses[1].Response);
        Assert.HasCount(2, service.Rows<Account>());
        Assert.AreEqual(1, service.Diagnostics.TotalRoundtrips);
        Assert.AreEqual(1, service.Diagnostics.RoundtripsOf<ExecuteMultipleRequest>());
    }

    [TestMethod]
    public void ExecuteMultiple_WithoutReturnResponses_ReturnsNothingOnSuccess()
    {
        var service = NewService();

        var response = (ExecuteMultipleResponse)service.Execute(Multiple(false, false, new CreateRequest { Target = NewAccount("A") }));

        Assert.IsFalse(response.IsFaulted);
        Assert.IsEmpty(response.Responses);
        Assert.HasCount(1, service.Rows<Account>());
    }

    [TestMethod]
    public void ExecuteMultiple_StopsAtFirstFaultUnlessContinueOnError()
    {
        var service = NewService();
        var missing = new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, Guid.NewGuid()) };

        var stopped = (ExecuteMultipleResponse)service.Execute(Multiple(false, false, missing, new CreateRequest { Target = NewAccount("A") }));
        var continued = (ExecuteMultipleResponse)service.Execute(Multiple(true, false, missing, new CreateRequest { Target = NewAccount("B") }));

        Assert.IsTrue(stopped.IsFaulted);
        var fault = stopped.Responses.Single();
        Assert.AreEqual(0, fault.RequestIndex);
        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.Fault.ErrorCode);
        Assert.IsTrue(continued.IsFaulted);
        Assert.HasCount(1, continued.Responses);
        Assert.AreEqual("B", service.Rows<Account>().Single().Name);
    }

    [TestMethod]
    public void ExecuteMultiple_WithoutSettings_StopsAtFault()
    {
        var service = NewService();
        var request = new ExecuteMultipleRequest { Requests = [new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, Guid.NewGuid()) }, new CreateRequest { Target = NewAccount("A") }] };

        var response = (ExecuteMultipleResponse)service.Execute(request);

        Assert.IsTrue(response.IsFaulted);
        Assert.IsEmpty(service.Rows<Account>());
    }

    [TestMethod]
    public void ExecuteTransaction_CommitsAndReturnsResponses()
    {
        var service = NewService();
        var request = new ExecuteTransactionRequest { ReturnResponses = true, Requests = [new CreateRequest { Target = NewAccount("A") }, new CreateRequest { Target = NewAccount("B") }] };

        var response = (ExecuteTransactionResponse)service.Execute(request);

        Assert.HasCount(2, response.Responses);
        Assert.HasCount(2, service.Rows<Account>());
        Assert.AreEqual(1, service.Diagnostics.TotalRoundtrips);
    }

    [TestMethod]
    public void ExecuteTransaction_WithoutReturnResponses_ReturnsEmptyCollection()
    {
        var service = NewService();

        var response = (ExecuteTransactionResponse)service.Execute(new ExecuteTransactionRequest { Requests = [new CreateRequest { Target = NewAccount("A") }] });

        Assert.IsEmpty(response.Responses);
        Assert.HasCount(1, service.Rows<Account>());
    }

    [TestMethod]
    public void ExecuteTransaction_Fault_RollsBackAndReportsIndex()
    {
        var service = NewService();
        var existing = NewAccount("existing");
        service.Seed(existing);
        var request = new ExecuteTransactionRequest
        {
            Requests =
            [
                new CreateRequest { Target = NewAccount("A") },
                new UpdateRequest { Target = new Account { Id = existing.Id, Name = "changed" } },
                new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, Guid.NewGuid()) },
            ],
        };

        var exception = Assert.ThrowsExactly<FaultException<OrganizationServiceFault>>(() => service.Execute(request));

        var fault = (ExecuteTransactionFault)exception.Detail;
        Assert.AreEqual(2, fault.FaultedRequestIndex);
        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.ErrorCode);
        StringAssert.StartsWith(fault.Message, "Entity 'account' With Id");
        Assert.AreEqual(fault.Message, exception.Message);
        Assert.AreEqual("existing", service.Rows<Account>().Single().Name);
    }

    [TestMethod]
    public void ExecuteTransaction_OtherException_RollsBackAndRethrows()
    {
        var service = NewService();
        var request = new ExecuteTransactionRequest { Requests = [new CreateRequest { Target = NewAccount("A") }, new OrganizationRequest("acme_Unknown")] };

        Assert.ThrowsExactly<NotSupportedException>(() => service.Execute(request));

        Assert.IsEmpty(service.Rows<Account>());
        service.Create(NewAccount("after rollback"));
        Assert.HasCount(1, service.Rows<Account>());
    }

    private static ExecuteMultipleRequest Multiple(bool continueOnError, bool returnResponses, params OrganizationRequest[] requests)
    {
        var request = new ExecuteMultipleRequest
        {
            Settings = new ExecuteMultipleSettings { ContinueOnError = continueOnError, ReturnResponses = returnResponses },
            Requests = [],
        };
        request.Requests.AddRange(requests);
        return request;
    }
}
