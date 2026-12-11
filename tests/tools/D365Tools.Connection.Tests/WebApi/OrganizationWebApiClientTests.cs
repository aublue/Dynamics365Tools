// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.ServiceModel;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.WebApi;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class OrganizationWebApiClientTests : IDisposable
{
    private const string AccountId = "11111111-1111-1111-1111-111111111111";
    private const string OtherId = "22222222-2222-2222-2222-222222222222";
    private static readonly Guid Account = Guid.Parse(AccountId);
    private static readonly Guid Other = Guid.Parse(OtherId);

    private readonly FakeWebApi _fake = new();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => _fake.Dispose();

    [TestMethod]
    public async Task Create_WritesTypedValuesAndReturnsId()
    {
        _fake.NoContent(HttpMethod.Post, "accounts", FakeWebApi.Root + "accounts(" + AccountId + ")");
        using var client = _fake.Client();

        var id = await client.CreateAsync(
            new Entity("account")
            {
                ["name"] = "a",
                ["revenue"] = new Money(1.5m),
                ["industrycode"] = new OptionSetValue(3),
                ["tags"] = new OptionSetValueCollection([new OptionSetValue(1), new OptionSetValue(2)]),
                ["numberofemployees"] = 4,
                ["bignumber"] = 5L,
                ["share"] = 0.5m,
                ["ratio"] = 0.25,
                ["donotemail"] = true,
                ["lastusedincampaign"] = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc),
                ["accountid"] = Guid.Empty,
                ["data"] = new byte[] { 1, 2 },
                ["parentaccountid"] = new EntityReference("account", Other),
                ["ownerid"] = new EntityReference("systemuser", Other),
                ["description"] = null,
            },
            TestContext.CancellationToken);

        Assert.AreEqual(Account, id);
        var request = _fake.DataRequests.Single();
        Assert.AreEqual("POST", request.Method);
        Assert.AreEqual(FakeWebApi.Root + "accounts", request.Url);
        Assert.AreEqual(
            "{\"name\":\"a\",\"revenue\":1.5,\"industrycode\":3,\"tags\":\"1,2\",\"numberofemployees\":4,\"bignumber\":5,\"share\":0.5,\"ratio\":0.25,"
            + "\"donotemail\":true,\"lastusedincampaign\":\"2024-05-06T07:08:09Z\",\"accountid\":\"00000000-0000-0000-0000-000000000000\",\"data\":\"AQI=\","
            + "\"parentaccountid@odata.bind\":\"/accounts(" + OtherId + ")\",\"ownerid@odata.bind\":\"/systemusers(" + OtherId + ")\",\"description\":null}",
            request.Body);
    }

    [TestMethod]
    public async Task Create_WithId_SetsPrimaryIdAndSkipsClearedLookups()
    {
        _fake.NoContent(HttpMethod.Post, "accounts");
        using var client = _fake.Client();

        var id = await client.CreateAsync(new Entity("account", Account) { ["parentaccountid"] = null }, TestContext.CancellationToken);

        Assert.AreEqual(Guid.Empty, id);
        Assert.AreEqual("{\"accountid\":\"" + AccountId + "\"}", _fake.DataRequests.Single().Body);
    }

    [TestMethod]
    public async Task Create_UnsupportedValue_Throws()
    {
        using var client = _fake.Client();

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => client.CreateAsync(new Entity("account") { ["name"] = new EntityCollection() }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.WebApiValueUnsupported, exception.Error.Key);
        Assert.AreEqual("name", exception.Error.Arguments[0].Value);
        Assert.AreEqual("EntityCollection", exception.Error.Arguments[1].Value);
        Assert.AreEqual(0, _fake.DataRequests.Count);
    }

    [TestMethod]
    public async Task Update_PatchesWithIfMatchAndClearsLookups()
    {
        _fake.NoContent(HttpMethod.Patch, "accounts(").NoContent(HttpMethod.Delete, "accounts(");
        using var client = _fake.Client();

        await client.UpdateAsync(new Entity("account", Account) { ["accountid"] = Account, ["name"] = "b", ["parentaccountid"] = null }, TestContext.CancellationToken);

        var requests = _fake.DataRequests;
        Assert.AreEqual(2, requests.Count);
        Assert.AreEqual("PATCH", requests[0].Method);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")", requests[0].Url);
        Assert.AreEqual("{\"name\":\"b\"}", requests[0].Body);
        Assert.AreEqual("*", requests[0].Headers["If-Match"]);
        Assert.AreEqual("DELETE", requests[1].Method);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")/parentaccountid/$ref", requests[1].Url);
    }

    [TestMethod]
    public async Task UpdateAndDelete_WithRowVersion_SendVersionedIfMatch()
    {
        _fake.NoContent(HttpMethod.Patch, "accounts(").NoContent(HttpMethod.Delete, "accounts(");
        using var client = _fake.Client();

        await client.ExecuteAsync(new UpdateRequest { Target = new Entity("account", Account) { RowVersion = "5" }, ConcurrencyBehavior = ConcurrencyBehavior.IfRowVersionMatches }, TestContext.CancellationToken);
        await client.ExecuteAsync(new DeleteRequest { Target = new EntityReference("account", Account) { RowVersion = "6" }, ConcurrencyBehavior = ConcurrencyBehavior.IfRowVersionMatches }, TestContext.CancellationToken);
        await client.ExecuteAsync(new DeleteRequest { Target = new EntityReference("account", Account) { RowVersion = "6" }, ConcurrencyBehavior = ConcurrencyBehavior.AlwaysOverwrite }, TestContext.CancellationToken);

        var requests = _fake.DataRequests;
        Assert.AreEqual("W/\"5\"", requests[0].Headers["If-Match"]);
        Assert.AreEqual("W/\"6\"", requests[1].Headers["If-Match"]);
        Assert.AreEqual("*", requests[2].Headers["If-Match"]);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")", requests[1].Url);
    }

    [TestMethod]
    public async Task Update_Fault_KeepsErrorCode()
    {
        _fake.Error(HttpMethod.Patch, "accounts(", "0x80060882", HttpStatusCode.PreconditionFailed);
        using var client = _fake.Client();

        var fault = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => client.UpdateAsync(new Entity("account", Account) { ["name"] = "x" }, TestContext.CancellationToken));

        Assert.AreEqual(unchecked((int)0x80060882), fault.Detail.ErrorCode);
    }

    [TestMethod]
    public async Task Retrieve_SelectsLookupsAsValuesAndReadsTypedRow()
    {
        _fake.Json(
            HttpMethod.Get,
            "accounts(",
            """
            {"@odata.context":"x","@odata.etag":"W/\"123\"","accountid":"11111111-1111-1111-1111-111111111111","name":"a","revenue":1.5,
             "revenue@OData.Community.Display.V1.FormattedValue":"€1.50","industrycode":3,"industrycode@OData.Community.Display.V1.FormattedValue":"Retail",
             "statecode":0,"statuscode":1,"tags":"1,2","numberofemployees":4,"bignumber":5,"share":0.5,"ratio":0.25,"donotemail":true,
             "lastusedincampaign":"2024-05-06T07:08:09Z","_ownerid_value":"22222222-2222-2222-2222-222222222222",
             "_ownerid_value@Microsoft.Dynamics.CRM.lookuplogicalname":"systemuser","_ownerid_value@OData.Community.Display.V1.FormattedValue":"Admin",
             "_parentaccountid_value":null,".odd":1,"ab_value":"v","_underscored":"u","unknownint":7,"unknownnegative":-3,"unknownlarge":3000000000,"unknowndecimal":7.5,"unknownbool":false,"unknowntext":"t","complex":{"a":1},"list":[1]}
            """);
        using var client = _fake.Client();

        var row = await client.RetrieveAsync("account", Account, new ColumnSet("name", "ownerid", "parentaccountid", "missing"), TestContext.CancellationToken);

        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")?$select=name,_ownerid_value,_parentaccountid_value,missing", _fake.DataRequests.Single().Url);
        Assert.AreEqual("account", row.LogicalName);
        Assert.AreEqual(Account, row.Id);
        Assert.AreEqual("123", row.RowVersion);
        Assert.AreEqual(Account, row["accountid"]);
        Assert.AreEqual("a", row["name"]);
        Assert.AreEqual(1.5m, row.GetAttributeValue<Money>("revenue").Value);
        Assert.AreEqual("€1.50", row.FormattedValues["revenue"]);
        Assert.AreEqual(3, row.GetAttributeValue<OptionSetValue>("industrycode").Value);
        Assert.AreEqual("Retail", row.FormattedValues["industrycode"]);
        Assert.AreEqual(0, row.GetAttributeValue<OptionSetValue>("statecode").Value);
        Assert.AreEqual(1, row.GetAttributeValue<OptionSetValue>("statuscode").Value);
        CollectionAssert.AreEqual(new[] { 1, 2 }, row.GetAttributeValue<OptionSetValueCollection>("tags").Select(option => option.Value).ToArray());
        Assert.AreEqual(4, row["numberofemployees"]);
        Assert.AreEqual(5L, row["bignumber"]);
        Assert.AreEqual(0.5m, row["share"]);
        Assert.AreEqual(0.25, row["ratio"]);
        Assert.AreEqual(true, row["donotemail"]);
        Assert.AreEqual(new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc), row["lastusedincampaign"]);
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)row["lastusedincampaign"]).Kind);
        var owner = row.GetAttributeValue<EntityReference>("ownerid");
        Assert.AreEqual(new EntityReference("systemuser", Other), owner);
        Assert.AreEqual("Admin", owner.Name);
        Assert.AreEqual("Admin", row.FormattedValues["ownerid"]);
        Assert.IsFalse(row.Contains("parentaccountid"));
        Assert.AreEqual(7, row["unknownint"]);
        Assert.AreEqual(7.5m, row["unknowndecimal"]);
        Assert.AreEqual(-3, row["unknownnegative"]);
        Assert.AreEqual(3000000000m, row["unknownlarge"]);
        Assert.AreEqual(false, row["unknownbool"]);
        Assert.AreEqual("t", row["unknowntext"]);
        Assert.IsFalse(row.Contains("complex"));
        Assert.IsFalse(row.Contains("list"));
        Assert.IsFalse(row.Contains("@odata.context"));
        Assert.AreEqual("odd", row.GetAttributeValue<AliasedValue>(".odd").AttributeLogicalName);
        Assert.AreEqual(string.Empty, row.GetAttributeValue<AliasedValue>(".odd").EntityLogicalName);
        Assert.AreEqual("v", row["ab_value"]);
        Assert.AreEqual("u", row["_underscored"]);
        Assert.AreEqual(23, row.Attributes.Count);
    }

    [TestMethod]
    public async Task Retrieve_AllColumns_HasNoSelectAndKeepsRequestedId()
    {
        _fake.Json(HttpMethod.Get, "accounts(", """{"name":"a","@odata.etag":null}""");
        using var client = _fake.Client();

        var row = await client.RetrieveAsync("account", Account, new ColumnSet(true), TestContext.CancellationToken);
        var none = (RetrieveResponse)await client.ExecuteAsync(new RetrieveRequest { Target = new EntityReference("account", Account) }, TestContext.CancellationToken);

        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")", _fake.DataRequests[0].Url);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")?$select=accountid", _fake.DataRequests[1].Url);
        Assert.AreEqual(Account, row.Id);
        Assert.IsNull(row.RowVersion);
        Assert.AreEqual(Account, none.Entity.Id);
    }

    [TestMethod]
    public async Task RetrieveMultiple_SendsFetchXmlAndReadsPagingAndAliases()
    {
        _fake.Json(
            HttpMethod.Get,
            "contacts?",
            """
            {"value":[{"contactid":"22222222-2222-2222-2222-222222222222","lastname":"c",
               "parent.revenue":2.5,"parent.ownerid":"11111111-1111-1111-1111-111111111111","parent.ownerid@Microsoft.Dynamics.CRM.lookuplogicalname":"team",
               "other1.x":"y"}],
             "@Microsoft.Dynamics.CRM.totalrecordcount":10,"@Microsoft.Dynamics.CRM.morerecords":true,
             "@Microsoft.Dynamics.CRM.fetchxmlpagingcookie":"<cookie pagenumber=\"2\" pagingcookie=\"%253ccookie%2520page%253d%25221%2522%253e%253c%252fcookie%253e\" istracking=\"False\" />"}
            """);
        using var client = _fake.Client();
        var query = new QueryExpression("contact") { ColumnSet = new ColumnSet("lastname") };
        var link = query.AddLink("account", "parentcustomerid", "accountid");
        link.EntityAlias = "parent";
        link.Columns = new ColumnSet("revenue", "ownerid");

        var page = await client.RetrieveMultipleAsync(query, TestContext.CancellationToken);

        var request = _fake.DataRequests.Single();
        Assert.AreEqual(FakeWebApi.Root + "contacts?fetchXml=" + FetchXmlWriter.Write(query), request.Url);
        Assert.AreEqual("contact", page.EntityName);
        Assert.IsTrue(page.MoreRecords);
        Assert.AreEqual(10, page.TotalRecordCount);
        Assert.AreEqual("<cookie page=\"1\"></cookie>", page.PagingCookie);
        var row = page.Entities.Single();
        Assert.AreEqual(Other, row.Id);
        var revenue = row.GetAttributeValue<AliasedValue>("parent.revenue");
        Assert.AreEqual("account", revenue.EntityLogicalName);
        Assert.AreEqual("revenue", revenue.AttributeLogicalName);
        Assert.AreEqual(2.5m, ((Money)revenue.Value).Value);
        Assert.AreEqual(new EntityReference("team", Account), row.GetAttributeValue<AliasedValue>("parent.ownerid").Value);
        var unknown = row.GetAttributeValue<AliasedValue>("other1.x");
        Assert.AreEqual("other1", unknown.EntityLogicalName);
        Assert.AreEqual("y", unknown.Value);
    }

    [TestMethod]
    public async Task RetrieveMultiple_WithoutAnnotations_HasDefaults()
    {
        _fake.Json(HttpMethod.Get, "accounts?", "{}");
        using var client = _fake.Client();

        var page = await client.RetrieveMultipleAsync(new FetchExpression("<fetch><entity name='account'/></fetch>"), TestContext.CancellationToken);

        Assert.AreEqual(0, page.Entities.Count);
        Assert.IsFalse(page.MoreRecords);
        Assert.IsNull(page.PagingCookie);
        Assert.AreEqual(-1, page.TotalRecordCount);
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow("<cookie pagenumber=\"2\" />", null)]
    [DataRow("<cookie pagingcookie=\"a%2520b\" />", "a b")]
    public void Cookie_IsTheDoublyEncodedAttribute(string? annotation, string? cookie)
    {
        Assert.AreEqual(cookie, RetrieveMultipleHandler.Cookie(annotation));
    }

    [TestMethod]
    public async Task AssociateAndDisassociate_UseRelationshipAsNavigation()
    {
        _fake.NoContent(HttpMethod.Post, "accounts(").NoContent(HttpMethod.Delete, "accounts(");
        using var client = _fake.Client();
        var relationship = new Relationship("accountleads_association");
        var leads = new EntityReferenceCollection { new EntityReference("lead", Other), new EntityReference("lead", Account) };

        await client.AssociateAsync("account", Account, relationship, leads, TestContext.CancellationToken);
        await client.DisassociateAsync("account", Account, relationship, [new EntityReference("lead", Other)], TestContext.CancellationToken);
        await client.ExecuteAsync(new AssociateRequest { Target = new EntityReference("account", Account), Relationship = relationship }, TestContext.CancellationToken);

        var requests = _fake.DataRequests;
        Assert.AreEqual(3, requests.Count);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")/accountleads_association/$ref", requests[0].Url);
        Assert.AreEqual("{\"@odata.id\":\"" + FakeWebApi.Root + "leads(" + OtherId + ")\"}", requests[0].Body);
        Assert.AreEqual("{\"@odata.id\":\"" + FakeWebApi.Root + "leads(" + AccountId + ")\"}", requests[1].Body);
        Assert.AreEqual("DELETE", requests[2].Method);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")/accountleads_association(" + OtherId + ")/$ref", requests[2].Url);
    }

    [TestMethod]
    public async Task SetState_PatchesStateAndStatus()
    {
        _fake.NoContent(HttpMethod.Patch, "accounts(");
        using var client = _fake.Client();

        var response = await client.ExecuteAsync(new SetStateRequest { EntityMoniker = new EntityReference("account", Account), State = new OptionSetValue(1), Status = new OptionSetValue(2) }, TestContext.CancellationToken);
        await client.ExecuteAsync(new SetStateRequest { EntityMoniker = new EntityReference("account", Account), State = new OptionSetValue(0), Status = new OptionSetValue(-1) }, TestContext.CancellationToken);
        await client.ExecuteAsync(new SetStateRequest { EntityMoniker = new EntityReference("account", Account), State = new OptionSetValue(0), Status = new OptionSetValue(0) }, TestContext.CancellationToken);
        var unset = new OrganizationRequest("SetState") { ["EntityMoniker"] = new EntityReference("account", Account), ["State"] = new OptionSetValue(1) };
        await client.ExecuteAsync(unset, TestContext.CancellationToken);

        Assert.IsInstanceOfType<SetStateResponse>(response);
        var requests = _fake.DataRequests;
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")", requests[0].Url);
        Assert.AreEqual("{\"statecode\":1,\"statuscode\":2}", requests[0].Body);
        Assert.AreEqual("*", requests[0].Headers["If-Match"]);
        Assert.AreEqual("{\"statecode\":0}", requests[1].Body);
        Assert.AreEqual("{\"statecode\":0,\"statuscode\":0}", requests[2].Body);
        Assert.AreEqual("{\"statecode\":1}", requests[3].Body);
    }

    [TestMethod]
    public async Task ExecuteMultiple_StopsAtFirstFaultByDefault()
    {
        _fake.NoContent(HttpMethod.Post, "accounts", FakeWebApi.Root + "accounts(" + AccountId + ")");
        _fake.Error(HttpMethod.Delete, "accounts(", "0x80040217", HttpStatusCode.NotFound);
        using var client = _fake.Client();
        var request = new ExecuteMultipleRequest
        {
            Requests = [Create(), new DeleteRequest { Target = new EntityReference("account", Other) }, Create()],
            Settings = new ExecuteMultipleSettings(),
        };

        var response = (ExecuteMultipleResponse)await client.ExecuteAsync(request, TestContext.CancellationToken);

        Assert.IsTrue(response.IsFaulted);
        var item = response.Responses.Single();
        Assert.AreEqual(1, item.RequestIndex);
        Assert.AreEqual(unchecked((int)0x80040217), item.Fault.ErrorCode);
        Assert.IsNull(item.Response);
        Assert.AreEqual(2, _fake.DataRequests.Count);
    }

    [TestMethod]
    public async Task ExecuteMultiple_ContinuesAndReturnsResponses()
    {
        _fake.NoContent(HttpMethod.Post, "accounts", FakeWebApi.Root + "accounts(" + AccountId + ")");
        _fake.Error(HttpMethod.Delete, "accounts(", "0x80040217", HttpStatusCode.NotFound);
        using var client = _fake.Client();
        var request = new ExecuteMultipleRequest
        {
            Requests = [Create(), new DeleteRequest { Target = new EntityReference("account", Other) }, Create()],
            Settings = new ExecuteMultipleSettings { ContinueOnError = true, ReturnResponses = true },
        };

        var response = (ExecuteMultipleResponse)await client.ExecuteAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(3, response.Responses.Count);
        Assert.AreEqual(Account, ((CreateResponse)response.Responses[2].Response).id);
        Assert.AreEqual(2, response.Responses[2].RequestIndex);
        Assert.IsNull(response.Responses[0].Fault);
        Assert.IsNotNull(response.Responses[1].Fault);
    }

    [TestMethod]
    public async Task ExecuteMultiple_WithoutFaultOrSettings_ReturnsNothing()
    {
        _fake.NoContent(HttpMethod.Post, "accounts");
        using var client = _fake.Client();
        var request = new OrganizationRequest("ExecuteMultiple") { ["Requests"] = new OrganizationRequestCollection { Create(), Create() } };

        var response = (ExecuteMultipleResponse)await client.ExecuteAsync(request, TestContext.CancellationToken);
        var empty = (ExecuteMultipleResponse)await client.ExecuteAsync(new OrganizationRequest("ExecuteMultiple"), TestContext.CancellationToken);

        Assert.IsFalse(response.IsFaulted);
        Assert.AreEqual(0, response.Responses.Count);
        Assert.AreEqual(2, _fake.DataRequests.Count);
        Assert.AreEqual(0, empty.Responses.Count);
    }

    [TestMethod]
    public async Task ExecuteMultiple_NonFaultError_Propagates()
    {
        using var client = _fake.Client();
        var request = new ExecuteMultipleRequest { Requests = [new StageAndUpgradeAsyncRequest()], Settings = new ExecuteMultipleSettings { ContinueOnError = true } };

        await Assert.ThrowsExactlyAsync<D365Exception>(() => client.ExecuteAsync(request, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ExecuteTransaction_SendsOneChangeSet()
    {
        _fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(
            HttpStatusCode.OK,
            "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 204 No Content\r\nOData-EntityId: " + FakeWebApi.Root + "accounts(" + AccountId + ")\r\n\r\n"
            + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 204 No Content\r\n\r\n"
            + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 204 No Content\r\n\r\n"
            + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 204 No Content\r\n\r\n--r--\r\n",
            "multipart/mixed; boundary=r"));
        using var client = _fake.Client();
        var request = new ExecuteTransactionRequest
        {
            Requests =
            [
                Create(),
                new AssociateRequest { Target = new EntityReference("account", Account), Relationship = new Relationship("r"), RelatedEntities = [new EntityReference("lead", Other), new EntityReference("lead", Account)] },
                new DeleteRequest { Target = new EntityReference("account", Other) },
            ],
            ReturnResponses = true,
        };

        var response = (ExecuteTransactionResponse)await client.ExecuteAsync(request, TestContext.CancellationToken);
        var silent = (ExecuteTransactionResponse)await client.ExecuteAsync(new ExecuteTransactionRequest { Requests = request.Requests }, TestContext.CancellationToken);

        Assert.AreEqual(3, response.Responses.Count);
        Assert.AreEqual(Account, ((CreateResponse)response.Responses[0]).id);
        Assert.IsInstanceOfType<AssociateResponse>(response.Responses[1]);
        Assert.IsInstanceOfType<DeleteResponse>(response.Responses[2]);
        Assert.AreEqual(0, silent.Responses.Count);
        var batch = _fake.DataRequests[0];
        Assert.AreEqual(FakeWebApi.Root + "$batch", batch.Url);
        StringAssert.Contains(batch.Body, "Content-ID: 4\r\n");
        StringAssert.Contains(batch.Body, "DELETE " + FakeWebApi.Root + "accounts(" + OtherId + ") HTTP/1.1");
    }

    [TestMethod]
    public async Task ExecuteTransaction_Empty_SendsNothing_AndRefusesOtherRequests()
    {
        using var client = _fake.Client();

        var response = (ExecuteTransactionResponse)await client.ExecuteAsync(new OrganizationRequest("ExecuteTransaction") { ["ReturnResponses"] = true }, TestContext.CancellationToken);
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => client.ExecuteAsync(new ExecuteTransactionRequest { Requests = [new WhoAmIRequest()] }, TestContext.CancellationToken));

        Assert.AreEqual(0, response.Responses.Count);
        Assert.AreEqual(0, _fake.Requests.Count);
        Assert.AreEqual(ConnectionErrorKeys.WebApiRequestUnsupported, exception.Error.Key);
        Assert.AreEqual("ExecuteTransaction/WhoAmI", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Messages_FunctionsAndActions()
    {
        _fake.Json(HttpMethod.Get, "WhoAmI", "{\"UserId\":\"" + AccountId + "\",\"BusinessUnitId\":\"" + OtherId + "\",\"OrganizationId\":\"" + AccountId + "\"}");
        _fake.Json(HttpMethod.Get, "RetrieveVersion", """{"Version":"9.1.51.43"}""");
        _fake.Json(HttpMethod.Post, "ExportSolution", """{"ExportSolutionFile":"UEs="}""");
        _fake.Json(HttpMethod.Post, "ImportSolutionAsync", "{\"AsyncOperationId\":\"" + AccountId + "\",\"ImportJobKey\":\"k\"}");
        _fake.NoContent(HttpMethod.Post, "PublishXml").NoContent(HttpMethod.Post, "PublishAllXml").NoContent(HttpMethod.Post, "ImportSolution");
        using var client = _fake.Client();

        var whoAmI = (WhoAmIResponse)await client.ExecuteAsync(new WhoAmIRequest(), TestContext.CancellationToken);
        var version = (RetrieveVersionResponse)await client.ExecuteAsync(new RetrieveVersionRequest(), TestContext.CancellationToken);
        var export = (ExportSolutionResponse)await client.ExecuteAsync(new ExportSolutionRequest { SolutionName = "Main", Managed = true }, TestContext.CancellationToken);
        var import = (ImportSolutionAsyncResponse)await client.ExecuteAsync(new ImportSolutionAsyncRequest { CustomizationFile = [1], OverwriteUnmanagedCustomizations = false }, TestContext.CancellationToken);
        await client.ExecuteAsync(new ImportSolutionRequest { CustomizationFile = [2], ImportJobId = Other }, TestContext.CancellationToken);
        var publish = await client.ExecuteAsync(new PublishXmlRequest { ParameterXml = "<x/>" }, TestContext.CancellationToken);
        var publishAll = await client.ExecuteAsync(new PublishAllXmlRequest(), TestContext.CancellationToken);

        Assert.AreEqual(Account, whoAmI.UserId);
        Assert.AreEqual(Other, whoAmI.BusinessUnitId);
        Assert.AreEqual(Account, whoAmI.OrganizationId);
        Assert.AreEqual("9.1.51.43", version.Version);
        CollectionAssert.AreEqual("PK"u8.ToArray(), export.ExportSolutionFile);
        Assert.AreEqual(Account, import.AsyncOperationId);
        Assert.AreEqual("k", import.ImportJobKey);
        Assert.IsInstanceOfType<PublishXmlResponse>(publish);
        Assert.IsInstanceOfType<PublishAllXmlResponse>(publishAll);
        var requests = _fake.Requests;
        Assert.AreEqual("GET", requests[0].Method);
        Assert.AreEqual(FakeWebApi.Root + "WhoAmI", requests[0].Url);
        Assert.AreEqual(FakeWebApi.Root + "RetrieveVersion", requests[1].Url);
        Assert.AreEqual("POST", requests[2].Method);
        Assert.AreEqual("{\"SolutionName\":\"Main\",\"Managed\":true}", requests[2].Body);
        StringAssert.Contains(requests[3].Body, "\"CustomizationFile\":\"AQ==\"");
        StringAssert.Contains(requests[3].Body, "\"OverwriteUnmanagedCustomizations\":false");
        StringAssert.Contains(requests[4].Body, "\"CustomizationFile\":\"Ag==\"");
        StringAssert.Contains(requests[4].Body, "\"ImportJobId\":\"" + OtherId + "\"");
        Assert.AreEqual("{\"ParameterXml\":\"\\u003Cx/\\u003E\"}", requests[5].Body);
        Assert.AreEqual(FakeWebApi.Root + "PublishAllXml", requests[6].Url);
        Assert.AreEqual("{}", requests[6].Body);
    }

    [TestMethod]
    public async Task Function_WithoutBody_HasNoResults()
    {
        _fake.NoContent(HttpMethod.Get, "WhoAmI");
        using var client = _fake.Client();

        var response = await client.ExecuteAsync(new WhoAmIRequest(), TestContext.CancellationToken);

        Assert.IsInstanceOfType<WhoAmIResponse>(response);
        Assert.AreEqual(0, response.Results.Count);
    }

    [TestMethod]
    public async Task Action_UnsupportedParameter_Throws()
    {
        using var client = _fake.Client();

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => client.ExecuteAsync(new OrganizationRequest("PublishXml") { ["ParameterXml"] = new EntityCollection() }, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.WebApiValueUnsupported, exception.Error.Key);
        Assert.AreEqual("ParameterXml", exception.Error.Arguments[0].Value);
    }

    [TestMethod]
    public async Task Execute_UnsupportedOrNullRequest_Throws()
    {
        using var client = _fake.Client();

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => client.ExecuteAsync(new StageAndUpgradeAsyncRequest(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => client.ExecuteAsync(null!, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.WebApiRequestUnsupported, exception.Error.Key);
        Assert.AreEqual("StageAndUpgradeAsync", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public void SupportedRequests_ListsTheHandlers()
    {
        using var client = _fake.Client();

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Create", "Update", "Delete", "Associate", "Disassociate", "SetState", "ExecuteTransaction", "ExecuteMultiple", "Retrieve", "RetrieveMultiple",
                "RetrieveEntity", "RetrieveAllEntities", "RetrieveOptionSet", "RetrieveMetadataChanges", "WhoAmI", "RetrieveVersion", "ExportSolution",
                "ImportSolution", "ImportSolutionAsync", "PublishXml", "PublishAllXml", "RetrieveAttribute", "UpdateAttribute", "UpdateOptionValue",
                "RetrieveProvisionedLanguages", "RetrieveEntityRibbon", "RetrieveLocLabels", "SetLocLabels", "AddSolutionComponent",
            },
            client.SupportedRequests.ToArray());
    }

    [TestMethod]
    public async Task CreateAndReturn_CreatesThenRetrievesAllColumns()
    {
        _fake.NoContent(HttpMethod.Post, "accounts", FakeWebApi.Root + "accounts(" + AccountId + ")");
        _fake.Json(HttpMethod.Get, "accounts(", """{"name":"a"}""");
        using var client = _fake.Client();

        var row = await client.CreateAndReturnAsync(new Entity("account") { ["name"] = "a" }, TestContext.CancellationToken);

        Assert.AreEqual(Account, row.Id);
        Assert.AreEqual("a", row["name"]);
        Assert.AreEqual(FakeWebApi.Root + "accounts(" + AccountId + ")", _fake.DataRequests[1].Url);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => client.CreateAndReturnAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task OverloadsWithoutToken_AndSynchronousMethods_UseTheSameRequests()
    {
        _fake.NoContent(HttpMethod.Post, "accounts", FakeWebApi.Root + "accounts(" + AccountId + ")");
        _fake.Json(HttpMethod.Get, "accounts(", """{"name":"a"}""");
        _fake.Json(HttpMethod.Get, "accounts?", """{"value":[{"name":"b"}]}""");
        _fake.NoContent(HttpMethod.Patch, "accounts(").NoContent(HttpMethod.Delete, "accounts(");
        _fake.Json(HttpMethod.Get, "WhoAmI", "{\"UserId\":\"" + AccountId + "\"}");
        using var client = _fake.Client();
        var sync = client;
        var fetch = new FetchExpression("<fetch><entity name='account'/></fetch>");
        var relationship = new Relationship("r");

        Assert.AreEqual(Account, await client.CreateAsync(new Entity("account")));
        Assert.AreEqual("a", (await client.RetrieveAsync("account", Account, new ColumnSet(true)))["name"]);
        Assert.AreEqual("b", (await client.RetrieveMultipleAsync(fetch)).Entities.Single()["name"]);
        await client.UpdateAsync(new Entity("account", Account));
        await client.DeleteAsync("account", Account);
        await client.AssociateAsync("account", Account, relationship, []);
        await client.DisassociateAsync("account", Account, relationship, []);
        Assert.AreEqual(Account, ((WhoAmIResponse)await client.ExecuteAsync(new WhoAmIRequest())).UserId);
        Assert.AreEqual(Account, sync.Create(new Entity("account")));
        Assert.AreEqual("a", sync.Retrieve("account", Account, new ColumnSet(true))["name"]);
        Assert.AreEqual("b", sync.RetrieveMultiple(fetch).Entities.Single()["name"]);
        sync.Update(new Entity("account", Account));
        sync.Delete("account", Account);
        sync.Associate("account", Account, relationship, []);
        sync.Disassociate("account", Account, relationship, []);
        Assert.AreEqual(Account, ((WhoAmIResponse)sync.Execute(new WhoAmIRequest())).UserId);

        var methods = _fake.DataRequests.Select(request => request.Method).ToArray();
        CollectionAssert.AreEqual(new[] { "POST", "GET", "GET", "PATCH", "DELETE", "GET", "POST", "GET", "GET", "PATCH", "DELETE", "GET" }, methods);
    }

    [TestMethod]
    public async Task Dispose_DisposesTheHttpClient()
    {
        var client = _fake.Client();
        client.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.ExecuteAsync(new WhoAmIRequest(), TestContext.CancellationToken));
    }

    private static CreateRequest Create() => new() { Target = new Entity("account") { ["name"] = "n" } };
}
