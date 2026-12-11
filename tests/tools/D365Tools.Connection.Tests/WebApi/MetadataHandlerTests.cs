// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.WebApi;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class MetadataHandlerTests : IDisposable
{
    private const string Id = "11111111-1111-1111-1111-111111111111";

    private const string OptionsBatch =
        "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\n\r\n"
        + "{\"value\":[{\"LogicalName\":\"industrycode\",\"OptionSet\":{\"Name\":\"industry\",\"Options\":[{\"Value\":1},{\"Value\":2}]}},{\"LogicalName\":\"unknown\",\"OptionSet\":{}},{\"OptionSet\":{}}]}\r\n"
        + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\n\r\n{}\r\n"
        + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\n\r\n{\"value\":[{\"LogicalName\":\"name\",\"OptionSet\":{}}]}\r\n"
        + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\n\r\n{\"value\":[]}\r\n"
        + "--r\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\n\r\n"
        + "{\"value\":[{\"LogicalName\":\"donotemail\",\"OptionSet\":{\"Name\":\"yesno\",\"TrueOption\":{\"Value\":1},\"FalseOption\":{\"Value\":0}}}]}\r\n--r--\r\n";

    private readonly FakeWebApi _fake = new();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => _fake.Dispose();

    [TestMethod]
    public async Task RetrieveEntity_WithAttributes_AddsOptionsFromOneBatch()
    {
        _fake.Json(
            HttpMethod.Get,
            "EntityDefinitions(LogicalName='account')?$expand",
            """
            {"LogicalName":"account","Attributes":[
              {"@odata.type":"#Microsoft.Dynamics.CRM.PicklistAttributeMetadata","LogicalName":"industrycode"},
              {"@odata.type":"#Microsoft.Dynamics.CRM.StringAttributeMetadata","LogicalName":"name"},
              {"@odata.type":"#Microsoft.Dynamics.CRM.BooleanAttributeMetadata","LogicalName":"donotemail"}]}
            """);
        _fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.OK, OptionsBatch, "multipart/mixed; boundary=r"));
        using var client = _fake.Client();

        var response = (RetrieveEntityResponse)await client.ExecuteAsync(
            new RetrieveEntityRequest { LogicalName = "account", EntityFilters = EntityFilters.Entity | EntityFilters.Attributes },
            TestContext.CancellationToken);

        var metadata = response.EntityMetadata;
        CollectionAssert.AreEqual(new int?[] { 1, 2 }, ((PicklistAttributeMetadata)metadata.Attributes[0]).OptionSet.Options.Select(option => option.Value).ToArray());
        Assert.AreEqual(1, ((BooleanAttributeMetadata)metadata.Attributes[2]).OptionSet.TrueOption.Value);
        Assert.AreEqual(FakeWebApi.Root + "EntityDefinitions(LogicalName='account')?$expand=Keys,Attributes", _fake.Requests[0].Url);
        var batch = _fake.Requests[1].Body;
        foreach (var type in new[] { "Picklist", "MultiSelectPicklist", "State", "Status", "Boolean" })
        {
            StringAssert.Contains(batch, "GET " + FakeWebApi.Root + "EntityDefinitions(LogicalName='account')/Attributes/Microsoft.Dynamics.CRM." + type + "AttributeMetadata?$select=LogicalName&$expand=OptionSet HTTP/1.1");
        }

        Assert.AreEqual(2, _fake.Requests.Count);
        Assert.IsFalse(batch.Contains("changeset", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task RetrieveEntity_WithoutAttributes_ByMetadataId_HasNoBatch()
    {
        _fake.Json(HttpMethod.Get, "EntityDefinitions(" + Id + ")", """{"LogicalName":"account","OneToManyRelationships":[{"SchemaName":"r"}]}""");
        using var client = _fake.Client();

        var response = (RetrieveEntityResponse)await client.ExecuteAsync(
            new RetrieveEntityRequest { MetadataId = Guid.Parse(Id), EntityFilters = EntityFilters.Relationships },
            TestContext.CancellationToken);

        Assert.AreEqual("r", response.EntityMetadata.OneToManyRelationships.Single().SchemaName);
        Assert.AreEqual(FakeWebApi.Root + "EntityDefinitions(" + Id + ")?$expand=Keys,OneToManyRelationships,ManyToOneRelationships,ManyToManyRelationships", _fake.Requests.Single().Url);
    }

    [TestMethod]
    public async Task RetrieveEntity_AttributesMissing_StillMergesNothing()
    {
        _fake.Json(HttpMethod.Get, "EntityDefinitions(LogicalName='account')?$expand", """{"LogicalName":"account"}""");
        _fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.OK, OptionsBatch, "multipart/mixed; boundary=r"));
        using var client = _fake.Client();

        var response = (RetrieveEntityResponse)await client.ExecuteAsync(
            new RetrieveEntityRequest { LogicalName = "account", EntityFilters = EntityFilters.Attributes },
            TestContext.CancellationToken);

        Assert.IsNull(response.EntityMetadata.Attributes);
    }

    [TestMethod]
    public async Task RetrieveAllEntities_ReadsTheValueArray()
    {
        _fake.Json(HttpMethod.Get, "EntityDefinitions?$expand", """{"value":[{"LogicalName":"a"},{"LogicalName":"b"}]}""");
        using var client = _fake.Client();

        var response = (RetrieveAllEntitiesResponse)await client.ExecuteAsync(new RetrieveAllEntitiesRequest { EntityFilters = EntityFilters.Attributes }, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "a", "b" }, response.EntityMetadata.Select(entity => entity.LogicalName).ToArray());
        Assert.AreEqual(FakeWebApi.Root + "EntityDefinitions?$expand=Keys,Attributes", _fake.Requests.Single().Url);
    }

    [TestMethod]
    public async Task RetrieveOptionSet_ByNameAndById()
    {
        _fake.Json(HttpMethod.Get, "GlobalOptionSetDefinitions(", """{"@odata.type":"#Microsoft.Dynamics.CRM.OptionSetMetadata","Name":"budget","Options":[]}""");
        using var client = _fake.Client();

        var byName = (RetrieveOptionSetResponse)await client.ExecuteAsync(new RetrieveOptionSetRequest { Name = "budget" }, TestContext.CancellationToken);
        await client.ExecuteAsync(new RetrieveOptionSetRequest { MetadataId = Guid.Parse(Id) }, TestContext.CancellationToken);
        await client.ExecuteAsync(new RetrieveOptionSetRequest { Name = string.Empty, MetadataId = Guid.Parse(Id) }, TestContext.CancellationToken);

        Assert.AreEqual("budget", byName.OptionSetMetadata.Name);
        Assert.AreEqual(FakeWebApi.Root + "GlobalOptionSetDefinitions(Name='budget')", _fake.Requests[0].Url);
        Assert.AreEqual(FakeWebApi.Root + "GlobalOptionSetDefinitions(" + Id + ")", _fake.Requests[1].Url);
        Assert.AreEqual(FakeWebApi.Root + "GlobalOptionSetDefinitions(" + Id + ")", _fake.Requests[2].Url);
    }

    [TestMethod]
    public async Task RetrieveMetadataChanges_SendsAliasesAndReadsResponse()
    {
        _fake.Json(
            HttpMethod.Get,
            "RetrieveMetadataChanges(",
            """{"ServerVersionStamp":"s2","DeletedMetadata":null,"EntityMetadata":[{"LogicalName":"account","Attributes":[{"@odata.type":"#Microsoft.Dynamics.CRM.StringAttributeMetadata","LogicalName":"name"}]}]}""");
        using var client = _fake.Client();
        var query = new EntityQueryExpression { Properties = new MetadataPropertiesExpression("LogicalName") };

        var response = (RetrieveMetadataChangesResponse)await client.ExecuteAsync(
            new RetrieveMetadataChangesRequest { Query = query, ClientVersionStamp = "it's", DeletedMetadataFilters = DeletedMetadataFilters.Entity | DeletedMetadataFilters.Attribute },
            TestContext.CancellationToken);
        await client.ExecuteAsync(new OrganizationRequest("RetrieveMetadataChanges"), TestContext.CancellationToken);

        Assert.AreEqual("s2", response.ServerVersionStamp);
        Assert.IsNull(response.DeletedMetadata);
        Assert.IsInstanceOfType<StringAttributeMetadata>(response.EntityMetadata.Single().Attributes.Single());
        Assert.AreEqual(
            FakeWebApi.Root + "RetrieveMetadataChanges(Query=@p0,ClientVersionStamp=@p1,DeletedMetadataFilters=@p2)"
            + "?@p0={\"Properties\":{\"AllProperties\":false,\"PropertyNames\":[\"LogicalName\"]}}&@p1='it''s'&@p2=Microsoft.Dynamics.CRM.DeletedMetadataFilters'Default,Attribute'",
            _fake.Requests[0].Url);
        Assert.AreEqual(FakeWebApi.Root + "RetrieveMetadataChanges()", _fake.Requests[1].Url);
    }

    [TestMethod]
    public void DeletedFilters_UsesWebApiNames()
    {
        Assert.AreEqual(
            "Microsoft.Dynamics.CRM.DeletedMetadataFilters'Default,Attribute,Relationship,Label,OptionSet'",
            MetadataMessages.DeletedFilters(DeletedMetadataFilters.All));
        Assert.AreEqual("Microsoft.Dynamics.CRM.DeletedMetadataFilters'Label'", MetadataMessages.DeletedFilters(DeletedMetadataFilters.Label));
    }

    [TestMethod]
    public void MetadataQueryWriter_WritesPropertiesCriteriaAndSubQueries()
    {
        var query = new EntityQueryExpression
        {
            Properties = new MetadataPropertiesExpression { AllProperties = true },
            Criteria = new MetadataFilterExpression(Microsoft.Xrm.Sdk.Query.LogicalOperator.Or)
            {
                Conditions = { new MetadataConditionExpression("LogicalName", MetadataConditionOperator.Equals, "account") },
                Filters = { new MetadataFilterExpression(Microsoft.Xrm.Sdk.Query.LogicalOperator.And) { Conditions = { new MetadataConditionExpression("IsCustomEntity", MetadataConditionOperator.NotEquals, true) } } },
            },
            AttributeQuery = new AttributeQueryExpression { Properties = new MetadataPropertiesExpression("LogicalName") },
            RelationshipQuery = new RelationshipQueryExpression(),
            KeyQuery = new EntityKeyQueryExpression { Criteria = new MetadataFilterExpression { Conditions = { new MetadataConditionExpression("LogicalName", MetadataConditionOperator.Equals, null) } } },
            LabelQuery = new LabelQueryExpression { FilterLanguages = { 1033, 1031 } },
        };

        Assert.AreEqual(
            "{\"Properties\":{\"AllProperties\":true,\"PropertyNames\":[]},"
            + "\"Criteria\":{\"FilterOperator\":\"Or\",\"Conditions\":[{\"PropertyName\":\"LogicalName\",\"ConditionOperator\":\"Equals\",\"Value\":{\"Type\":\"System.String\",\"Value\":\"account\"}}],"
            + "\"Filters\":[{\"FilterOperator\":\"And\",\"Conditions\":[{\"PropertyName\":\"IsCustomEntity\",\"ConditionOperator\":\"NotEquals\",\"Value\":{\"Type\":\"System.Boolean\",\"Value\":\"1\"}}],\"Filters\":[]}]},"
            + "\"AttributeQuery\":{\"Properties\":{\"AllProperties\":false,\"PropertyNames\":[\"LogicalName\"]}},"
            + "\"RelationshipQuery\":{},"
            + "\"KeyQuery\":{\"Criteria\":{\"FilterOperator\":\"And\",\"Conditions\":[{\"PropertyName\":\"LogicalName\",\"ConditionOperator\":\"Equals\",\"Value\":{\"Type\":null,\"Value\":null}}],\"Filters\":[]}},"
            + "\"LabelQuery\":{\"FilterLanguages\":[1033,1031]}}",
            MetadataQueryWriter.Write(query).ToJsonString());
    }

    [TestMethod]
    public void MetadataQueryWriter_OnlyFilters_WritesCriteria()
    {
        var query = new EntityQueryExpression { Criteria = new MetadataFilterExpression { Filters = { new MetadataFilterExpression() } } };

        Assert.AreEqual(
            "{\"Criteria\":{\"FilterOperator\":\"And\",\"Conditions\":[],\"Filters\":[{\"FilterOperator\":\"And\",\"Conditions\":[],\"Filters\":[]}]}}",
            MetadataQueryWriter.Write(query).ToJsonString());
        Assert.AreEqual("{}", MetadataQueryWriter.Write(new EntityQueryExpression { Criteria = null! }).ToJsonString());
    }
}
