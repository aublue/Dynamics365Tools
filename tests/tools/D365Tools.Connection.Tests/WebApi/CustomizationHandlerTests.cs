// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class CustomizationHandlerTests : IDisposable
{
    private const string ColumnPath = "EntityDefinitions(LogicalName='acme_thing')/Attributes(LogicalName='acme_size')";

    private readonly FakeWebApi _fake = new();

    public TestContext TestContext { get; set; } = null!;

    public void Dispose() => _fake.Dispose();

    private static Label Label(params (string Text, int Language)[] labels)
    {
        var label = new Label();
        foreach (var (text, language) in labels)
        {
            label.LocalizedLabels.Add(new LocalizedLabel(text, language));
        }

        return label;
    }

    [TestMethod]
    public async Task RetrieveProvisionedLanguages_ReadsTheCodes()
    {
        _fake.Json(HttpMethod.Get, "RetrieveProvisionedLanguages", """{"RetrieveProvisionedLanguages":[1033,1031]}""");
        using var client = _fake.Client();

        var response = (RetrieveProvisionedLanguagesResponse)await client.ExecuteAsync(new RetrieveProvisionedLanguagesRequest(), TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { 1033, 1031 }, response.RetrieveProvisionedLanguages);
        Assert.AreEqual(FakeWebApi.Root + "RetrieveProvisionedLanguages", _fake.Requests.Single().Url);
    }

    [TestMethod]
    [DataRow(RibbonLocationFilters.All, "All")]
    [DataRow(RibbonLocationFilters.Form | RibbonLocationFilters.SubGrid, "Form,SubGrid")]
    public async Task RetrieveEntityRibbon_SendsAliases_AndReadsTheZip(RibbonLocationFilters filter, string literal)
    {
        _fake.Json(HttpMethod.Get, "RetrieveEntityRibbon(", """{"CompressedEntityXml":"AQID"}""");
        using var client = _fake.Client();

        var response = (RetrieveEntityRibbonResponse)await client.ExecuteAsync(
            new RetrieveEntityRibbonRequest { EntityName = "it's", RibbonLocationFilter = filter }, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, response.CompressedEntityXml);
        Assert.AreEqual(
            FakeWebApi.Root + "RetrieveEntityRibbon(EntityName=@p0,RibbonLocationFilter=@p1)?@p0='it''s'&@p1=Microsoft.Dynamics.CRM.RibbonLocationFilters'" + literal + "'",
            _fake.Requests.Single().Url);
    }

    [TestMethod]
    public async Task UpdateOptionValue_WritesLabelsAsComplexValues()
    {
        _fake.NoContent(HttpMethod.Post, "UpdateOptionValue");
        using var client = _fake.Client();

        await client.ExecuteAsync(
            new UpdateOptionValueRequest { EntityLogicalName = "acme_thing", AttributeLogicalName = "acme_size", Value = 7, Label = Label(("Klein", 1031)), MergeLabels = true },
            TestContext.CancellationToken);

        var body = JsonNode.Parse(_fake.Requests.Single().Body)!.AsObject();
        Assert.AreEqual("acme_thing", (string?)body["EntityLogicalName"]);
        Assert.AreEqual(7, (int?)body["Value"]);
        Assert.IsTrue((bool?)body["MergeLabels"]);
        Assert.AreEqual("""{"LocalizedLabels":[{"Label":"Klein","LanguageCode":1031}]}""", body["Label"]!.ToJsonString());
    }

    [TestMethod]
    public async Task RetrieveAttribute_Choice_LoadsTheOptionsWithTheTypeCast()
    {
        _fake.Json(HttpMethod.Get, ColumnPath, """{"@odata.type":"#Microsoft.Dynamics.CRM.PicklistAttributeMetadata","LogicalName":"acme_size","DisplayName":{"LocalizedLabels":[{"Label":"Size","LanguageCode":1033}]}}""");
        _fake.Json(HttpMethod.Get, ColumnPath + "/Microsoft.Dynamics.CRM.PicklistAttributeMetadata", """{"LogicalName":"acme_size","OptionSet":{"Name":"acme_size","Options":[{"Value":1,"ExternalValue":"S"}]}}""");
        using var client = _fake.Client();

        var response = (RetrieveAttributeResponse)await client.ExecuteAsync(
            new RetrieveAttributeRequest { EntityLogicalName = "acme_thing", LogicalName = "acme_size" }, TestContext.CancellationToken);

        var picklist = (PicklistAttributeMetadata)response.AttributeMetadata;
        Assert.AreEqual("Size", picklist.DisplayName.LocalizedLabels.Single().Label);
        Assert.AreEqual("S", picklist.OptionSet.Options.Single().ExternalValue);
        Assert.AreEqual(FakeWebApi.Root + ColumnPath + "/Microsoft.Dynamics.CRM.PicklistAttributeMetadata?$select=LogicalName&$expand=OptionSet", _fake.Requests[1].Url);
    }

    [TestMethod]
    public async Task RetrieveAttribute_ById_WithoutOptions_IsOneCall()
    {
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        _fake.Json(HttpMethod.Get, "EntityDefinitions(LogicalName='acme_thing')/Attributes(" + id + ")", """{"@odata.type":"#Microsoft.Dynamics.CRM.StringAttributeMetadata","LogicalName":"acme_name"}""");
        using var client = _fake.Client();

        var response = (RetrieveAttributeResponse)await client.ExecuteAsync(
            new RetrieveAttributeRequest { EntityLogicalName = "acme_thing", MetadataId = id }, TestContext.CancellationToken);

        Assert.IsInstanceOfType<StringAttributeMetadata>(response.AttributeMetadata);
        Assert.AreEqual(1, _fake.Requests.Count);
    }

    [TestMethod]
    public async Task UpdateAttribute_ReplacesTheLabelsOfTheCurrentDefinition_WithMergeHeaders()
    {
        _fake.Json(
            HttpMethod.Get,
            ColumnPath,
            """{"@odata.context":"ctx","@odata.type":"#Microsoft.Dynamics.CRM.PicklistAttributeMetadata","@Other":"x","LogicalName":"acme_size","RequiredLevel":{"Value":"None"},"DisplayName":{"LocalizedLabels":[]},"Description":{"LocalizedLabels":[{"Label":"keep","LanguageCode":1033}]}}""");
        _fake.NoContent(HttpMethod.Put, ColumnPath);
        using var client = _fake.Client();

        var response = await client.ExecuteAsync(
            new UpdateAttributeRequest
            {
                EntityName = "acme_thing",
                Attribute = new PicklistAttributeMetadata { LogicalName = "acme_size", DisplayName = Label(("Size", 1033), ("Größe", 1031)) },
                MergeLabels = true,
                SolutionUniqueName = "Acme",
            },
            TestContext.CancellationToken);

        Assert.IsInstanceOfType<UpdateAttributeResponse>(response);
        var put = _fake.Requests[1];
        Assert.AreEqual("PUT", put.Method);
        Assert.AreEqual("true", put.Headers["MSCRM.MergeLabels"]);
        Assert.AreEqual("Acme", put.Headers["MSCRM.SolutionUniqueName"]);
        Assert.AreEqual(
            """{"@odata.type":"#Microsoft.Dynamics.CRM.PicklistAttributeMetadata","LogicalName":"acme_size","RequiredLevel":{"Value":"None"},"DisplayName":{"LocalizedLabels":[{"Label":"Size","LanguageCode":1033},{"Label":"Größe","LanguageCode":1031}]},"Description":{"LocalizedLabels":[{"Label":"keep","LanguageCode":1033}]}}""",
            JsonNode.Parse(put.Body)!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [TestMethod]
    public async Task UpdateAttribute_ById_DescriptionOnly_WithoutMerge_AndSolution()
    {
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var path = "EntityDefinitions(LogicalName='acme_thing')/Attributes(" + id + ")";
        _fake.Json(HttpMethod.Get, path, """{"LogicalName":"acme_size","DisplayName":{"LocalizedLabels":[{"Label":"keep","LanguageCode":1033}]}}""");
        _fake.NoContent(HttpMethod.Put, path);
        using var client = _fake.Client();

        await client.ExecuteAsync(
            new UpdateAttributeRequest { EntityName = "acme_thing", Attribute = new PicklistAttributeMetadata { MetadataId = id, Description = Label(("d", 1033)) }, SolutionUniqueName = string.Empty },
            TestContext.CancellationToken);

        var put = _fake.Requests[1];
        Assert.AreEqual("false", put.Headers["MSCRM.MergeLabels"]);
        Assert.IsFalse(put.Headers.ContainsKey("MSCRM.SolutionUniqueName"));
        StringAssert.Contains(put.Body, "\"DisplayName\":{\"LocalizedLabels\":[{\"Label\":\"keep\"");
        StringAssert.Contains(put.Body, "\"Description\":{\"LocalizedLabels\":[{\"Label\":\"d\",\"LanguageCode\":1033}]}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task RetrieveLocLabels_PassesTheRecordAsAlias_AndReadsTheLabel(bool unpublished)
    {
        var user = Guid.Parse("22222222-2222-2222-2222-222222222222");
        _fake.Json(HttpMethod.Get, "RetrieveLocLabels(", """{"Label":{"LocalizedLabels":[{"Label":"Aktiv","LanguageCode":1031},{"Label":"Active","LanguageCode":1033}],"UserLocalizedLabel":{"Label":"Active","LanguageCode":1033}}}""");
        using var client = _fake.Client();

        var response = (RetrieveLocLabelsResponse)await client.ExecuteAsync(
            new RetrieveLocLabelsRequest { EntityMoniker = new EntityReference("systemuser", user), AttributeName = "it's", IncludeUnpublished = unpublished },
            TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "1031=Aktiv", "1033=Active" }, response.Label.LocalizedLabels.Select(label => label.LanguageCode + "=" + label.Label).ToArray());
        Assert.AreEqual(
            FakeWebApi.Root + "RetrieveLocLabels(EntityMoniker=@p0,AttributeName=@p1,IncludeUnpublished=@p2)?@p0="
            + "{'@odata.id':'systemusers(" + user + ")'}&@p1='it''s'&@p2=" + (unpublished ? "true" : "false"),
            _fake.DataRequests.Single().Url);
    }

    [TestMethod]
    public async Task RetrieveLocLabels_EmptyAnswer_HasNoLabel()
    {
        _fake.NoContent(HttpMethod.Get, "RetrieveLocLabels(");
        using var client = _fake.Client();

        var response = (RetrieveLocLabelsResponse)await client.ExecuteAsync(
            new RetrieveLocLabelsRequest { EntityMoniker = new EntityReference("systemuser", Guid.Empty), AttributeName = "name" }, TestContext.CancellationToken);

        Assert.IsNull(response.Label);
    }

    [TestMethod]
    public async Task SetLocLabels_PostsTheRecordAndTheLabels()
    {
        var user = Guid.Parse("22222222-2222-2222-2222-222222222222");
        _fake.NoContent(HttpMethod.Post, "SetLocLabels");
        using var client = _fake.Client();

        var response = await client.ExecuteAsync(
            new SetLocLabelsRequest { EntityMoniker = new EntityReference("systemuser", user), AttributeName = "name", Labels = [new LocalizedLabel("Aktiv", 1031), new LocalizedLabel("Active", 1033)] },
            TestContext.CancellationToken);

        Assert.IsInstanceOfType<SetLocLabelsResponse>(response);
        var request = _fake.DataRequests.Single();
        Assert.AreEqual(("POST", FakeWebApi.Root + "SetLocLabels"), (request.Method, request.Url));
        Assert.AreEqual(
            "{\"EntityMoniker\":{\"@odata.id\":\"systemusers(" + user + ")\"},\"AttributeName\":\"name\",\"Labels\":[{\"Label\":\"Aktiv\",\"LanguageCode\":1031},{\"Label\":\"Active\",\"LanguageCode\":1033}]}",
            JsonNode.Parse(request.Body)!.ToJsonString());
    }

    [TestMethod]
    public async Task SetLocLabels_WithoutLabels_SendsAnEmptyList()
    {
        _fake.NoContent(HttpMethod.Post, "SetLocLabels");
        using var client = _fake.Client();
        var request = new OrganizationRequest("SetLocLabels") { ["EntityMoniker"] = new EntityReference("systemuser", Guid.Empty), ["AttributeName"] = "name" };

        await client.ExecuteAsync(request, TestContext.CancellationToken);

        Assert.AreEqual("[]", JsonNode.Parse(_fake.DataRequests.Single().Body)!["Labels"]!.ToJsonString());
    }

    [TestMethod]
    public async Task AddSolutionComponent_PostsTheParameters_AndReadsTheId()
    {
        var id = Guid.Parse("33333333-3333-3333-3333-333333333333");
        _fake.Json(HttpMethod.Post, "AddSolutionComponent", "{\"id\":\"" + id + "\"}");
        using var client = _fake.Client();

        var response = (AddSolutionComponentResponse)await client.ExecuteAsync(
            new AddSolutionComponentRequest { ComponentId = id, ComponentType = 26, SolutionUniqueName = "Acme", AddRequiredComponents = false },
            TestContext.CancellationToken);

        Assert.AreEqual(id, response.id);
        var body = JsonNode.Parse(_fake.DataRequests.Single().Body)!;
        Assert.AreEqual((id.ToString(), 26, "Acme", false), ((string?)body["ComponentId"], (int?)body["ComponentType"], (string?)body["SolutionUniqueName"], (bool?)body["AddRequiredComponents"]));
    }

    [TestMethod]
    public async Task Retrieve_ReadsManagedProperties()
    {
        _fake.Json(
            HttpMethod.Get,
            "accounts(",
            """{"accountid":"11111111-1111-1111-1111-111111111111","iscustomizable":{"Value":true,"CanBeChanged":true,"ManagedPropertyLogicalName":"iscustomizableanddeletable"},"canbedeleted":{"Value":false,"ManagedPropertyLogicalName":"canbedeleted"},"other":{"Value":true}}""");
        using var client = _fake.Client();

        var row = await client.RetrieveAsync("account", Guid.Parse("11111111-1111-1111-1111-111111111111"), new Microsoft.Xrm.Sdk.Query.ColumnSet("iscustomizable"), TestContext.CancellationToken);

        var customizable = row.GetAttributeValue<BooleanManagedProperty>("iscustomizable");
        Assert.AreEqual((true, true), (customizable.Value, customizable.CanBeChanged));
        var deletable = row.GetAttributeValue<BooleanManagedProperty>("canbedeleted");
        Assert.AreEqual((false, false), (deletable.Value, deletable.CanBeChanged));
        Assert.IsFalse(row.Contains("other"));
        Assert.IsNull(D365Tools.Connection.WebApi.EntityJsonReader.ManagedProperty(JsonNode.Parse("""{"ManagedPropertyLogicalName":"x"}""")));
        Assert.IsNull(D365Tools.Connection.WebApi.EntityJsonReader.ManagedProperty(JsonValue.Create(1)));
    }
}
