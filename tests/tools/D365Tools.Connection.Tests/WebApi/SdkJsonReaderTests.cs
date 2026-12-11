// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.ServiceModel;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.WebApi;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class SdkJsonReaderTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Read_EntityMetadata_WithDerivedAttributesLabelsAndManagedProperties()
    {
        var json = JsonNode.Parse(
            """
            {"@odata.context":"x","LogicalName":"account","EntitySetName":"accounts","MetadataId":"11111111-1111-1111-1111-111111111111",
             "IsCustomEntity":false,"ObjectTypeCode":1,"UnknownProperty":"ignored",
             "DisplayName":{"LocalizedLabels":[{"Label":"Account","LanguageCode":1033}],"UserLocalizedLabel":{"Label":"Account","LanguageCode":1033}},
             "IsAuditEnabled":{"Value":true,"CanBeChanged":false,"ManagedPropertyLogicalName":"canmodifyauditsettings"},
             "Attributes":[
              {"@odata.type":"#Microsoft.Dynamics.CRM.StringAttributeMetadata","LogicalName":"name","AttributeType":"String","MaxLength":160,
               "AttributeTypeName":{"Value":"StringType"},"RequiredLevel":{"Value":"ApplicationRequired","CanBeChanged":true},"AttributeOf":null},
              {"@odata.type":"#Microsoft.Dynamics.CRM.LookupAttributeMetadata","LogicalName":"parentaccountid","AttributeType":"Lookup","Targets":["account"]},
              {"@odata.type":"#Microsoft.Dynamics.CRM.NotAType","LogicalName":"odd","AttributeType":"NewTypeCode"},
              {"LogicalName":"plain","AttributeType":2}],
             "Keys":[{"LogicalName":"key","KeyAttributes":["name"]}]}
            """);

        var metadata = (EntityMetadata)SdkJsonReader.Read(json, typeof(EntityMetadata))!;

        Assert.AreEqual("account", metadata.LogicalName);
        Assert.AreEqual("accounts", metadata.EntitySetName);
        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), metadata.MetadataId);
        Assert.IsFalse(metadata.IsCustomEntity);
        Assert.AreEqual(1, metadata.ObjectTypeCode);
        Assert.AreEqual("Account", metadata.DisplayName.UserLocalizedLabel.Label);
        Assert.AreEqual(1033, metadata.DisplayName.LocalizedLabels.Single().LanguageCode);
        Assert.IsTrue(metadata.IsAuditEnabled.Value);
        Assert.IsFalse(metadata.IsAuditEnabled.CanBeChanged);
        var name = (StringAttributeMetadata)metadata.Attributes[0];
        Assert.AreEqual(160, name.MaxLength);
        Assert.AreEqual(AttributeTypeCode.String, name.AttributeType);
        Assert.AreEqual("StringType", name.AttributeTypeName.Value);
        Assert.AreEqual(AttributeRequiredLevel.ApplicationRequired, name.RequiredLevel.Value);
        Assert.IsNull(name.AttributeOf);
        CollectionAssert.AreEqual(new[] { "account" }, ((LookupAttributeMetadata)metadata.Attributes[1]).Targets);
        Assert.AreEqual(typeof(AttributeMetadata), metadata.Attributes[2].GetType());
        Assert.IsNull(metadata.Attributes[2].AttributeType);
        Assert.AreEqual(AttributeTypeCode.DateTime, metadata.Attributes[3].AttributeType);
        CollectionAssert.AreEqual(new[] { "name" }, metadata.Keys.Single().KeyAttributes);
    }

    [TestMethod]
    public void Read_OptionSets_WithAbstractDeclaredType()
    {
        var picklist = JsonNode.Parse(
            """{"@odata.type":"#Microsoft.Dynamics.CRM.OptionSetMetadata","Name":"budget","IsGlobal":true,"Options":[{"Value":1,"Label":{"LocalizedLabels":[]}},{"Value":2}]}""");
        var boolean = JsonNode.Parse(
            """{"@odata.type":"#Microsoft.Dynamics.CRM.BooleanOptionSetMetadata","Name":"yesno","TrueOption":{"Value":1},"FalseOption":{"Value":0}}""");

        var options = (OptionSetMetadata)SdkJsonReader.Read(picklist, typeof(OptionSetMetadataBase))!;
        var flags = (BooleanOptionSetMetadata)SdkJsonReader.Read(boolean, typeof(OptionSetMetadataBase))!;

        Assert.AreEqual("budget", options.Name);
        Assert.IsTrue(options.IsGlobal);
        CollectionAssert.AreEqual(new int?[] { 1, 2 }, options.Options.Select(option => option.Value).ToArray());
        Assert.AreEqual(1, flags.TrueOption.Value);
        Assert.AreEqual(0, flags.FalseOption.Value);
        Assert.IsNull(SdkJsonReader.Read(JsonNode.Parse("""{"Name":"x"}"""), typeof(OptionSetMetadataBase)));
        var unrelated = SdkJsonReader.Read(JsonNode.Parse("""{"@odata.type":"#Microsoft.Dynamics.CRM.EntityMetadata","LogicalName":"x"}"""), typeof(AttributeMetadata));
        Assert.AreEqual(typeof(AttributeMetadata), unrelated!.GetType());
    }

    [TestMethod]
    public void Read_Scalars()
    {
        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), SdkJsonReader.Read(JsonValue.Create("11111111-1111-1111-1111-111111111111"), typeof(Guid)));
        Assert.AreEqual(5L, SdkJsonReader.Read(JsonNode.Parse("5"), typeof(long)));
        Assert.AreEqual(1.5, SdkJsonReader.Read(JsonNode.Parse("1.5"), typeof(double)));
        Assert.AreEqual(1.5m, SdkJsonReader.Read(JsonNode.Parse("1.5"), typeof(decimal)));
        Assert.AreEqual(7, SdkJsonReader.Read(JsonNode.Parse("7"), typeof(int?)));
        Assert.AreEqual(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc), SdkJsonReader.Read(JsonValue.Create("2024-01-02T03:04:05Z"), typeof(DateTime)));
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)SdkJsonReader.Read(JsonValue.Create("2024-01-02T03:04:05"), typeof(DateTime))!).Kind);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, (byte[])SdkJsonReader.Read(JsonValue.Create("AQI="), typeof(byte[]))!);
        Assert.AreEqual(EntityFilters.Attributes, SdkJsonReader.Read(JsonValue.Create("Attributes"), typeof(EntityFilters)));
        Assert.AreEqual(EntityFilters.Entity | EntityFilters.Attributes, SdkJsonReader.Read(JsonValue.Create("Entity, Attributes"), typeof(EntityFilters)));
        Assert.AreEqual(EntityFilters.Privileges, SdkJsonReader.Read(JsonNode.Parse("4"), typeof(EntityFilters)));
    }

    [TestMethod]
    public void Read_UnreadableValues_AreNull()
    {
        Assert.IsNull(SdkJsonReader.Read(null, typeof(string)));
        Assert.IsNull(SdkJsonReader.Read(JsonValue.Create("not a guid"), typeof(Guid)));
        Assert.IsNull(SdkJsonReader.Read(JsonValue.Create("text"), typeof(int)));
        Assert.IsNull(SdkJsonReader.Read(JsonValue.Create("Unknown"), typeof(EntityFilters)));
        Assert.IsNull(SdkJsonReader.Read(JsonValue.Create("x"), typeof(Label)));
        Assert.IsNull(SdkJsonReader.Read(JsonNode.Parse("{}"), typeof(object)));
        Assert.IsNull(SdkJsonReader.Read(JsonNode.Parse("[1]"), typeof(object)));
        Assert.IsNull(SdkJsonReader.Read(JsonNode.Parse("[1]"), typeof(System.Collections.Generic.ICollection<int>)));
    }

    [TestMethod]
    public void Read_Collections()
    {
        var guids = (DataCollection<Guid>)SdkJsonReader.Read(JsonNode.Parse("""["11111111-1111-1111-1111-111111111111"]"""), typeof(DataCollection<Guid>))!;
        var entities = (EntityMetadataCollection)SdkJsonReader.Read(JsonNode.Parse("""[{"LogicalName":"a"},{"LogicalName":"b"}]"""), typeof(EntityMetadataCollection))!;
        var numbers = (int[])SdkJsonReader.Read(JsonNode.Parse("[1,2]"), typeof(int[]))!;

        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), guids.Single());
        CollectionAssert.AreEqual(new[] { "a", "b" }, entities.Select(entity => entity.LogicalName).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, numbers);
    }

    [TestMethod]
    public void Read_DeletedMetadata_FromKeysAndValues()
    {
        var json = JsonNode.Parse(
            """{"Count":2,"Keys":["Default","Attribute","Unknown"],"Values":[["11111111-1111-1111-1111-111111111111"],["22222222-2222-2222-2222-222222222222"],[]]}""");

        var deleted = (DeletedMetadataCollection)SdkJsonReader.Read(json, typeof(DeletedMetadataCollection))!;

        Assert.AreEqual(2, deleted.Count);
        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), deleted[DeletedMetadataFilters.Entity].Single());
        Assert.AreEqual(Guid.Parse("22222222-2222-2222-2222-222222222222"), deleted[DeletedMetadataFilters.Attribute].Single());
        Assert.AreEqual(0, ((DeletedMetadataCollection)SdkJsonReader.Read(JsonNode.Parse("{}"), typeof(DeletedMetadataCollection))!).Count);
        Assert.AreEqual(0, ((DeletedMetadataCollection)SdkJsonReader.Read(JsonNode.Parse("""{"Keys":["Default"]}"""), typeof(DeletedMetadataCollection))!).Count);
    }

    [TestMethod]
    public void Read_TypeWithoutParameterlessConstructor_IsCreatedUninitialized()
    {
        var level = (AttributeRequiredLevelManagedProperty)SdkJsonReader.Read(JsonNode.Parse("""{"Value":"SystemRequired"}"""), typeof(AttributeRequiredLevelManagedProperty))!;

        Assert.AreEqual(AttributeRequiredLevel.SystemRequired, level.Value);
    }

    [TestMethod]
    public void ParseTable_ReadsColumnsAndLookups()
    {
        var table = MetadataCatalog.ParseTable(JsonNode.Parse(FakeWebApi.Account)!.AsObject());

        Assert.AreEqual("account", table.Name);
        Assert.AreEqual("accounts", table.EntitySet);
        Assert.AreEqual("accountid", table.PrimaryId);
        Assert.AreEqual(AttributeTypeCode.Money, table.Column("revenue")!.Type);
        Assert.AreEqual("MultiSelectPicklistType", table.Column("tags")!.TypeName);
        Assert.AreEqual(AttributeTypeCode.Virtual, table.Column("newtype")!.Type);
        Assert.IsNull(table.Column("newtype")!.TypeName);
        Assert.IsNull(table.Column("missing"));
        Assert.IsTrue(table.Column("parentaccountid")!.IsLookup);
        Assert.IsTrue(table.Column("ownerid")!.IsLookup);
        Assert.IsFalse(table.Column("name")!.IsLookup);
        Assert.AreEqual("parentaccountid", table.NavigationProperty("parentaccountid", "account"));
        Assert.AreEqual("ownerid", table.NavigationProperty("ownerid", "systemuser"));
        Assert.AreEqual("unknown", table.NavigationProperty("unknown", "account"));
        Assert.IsTrue(new ColumnShape("c", AttributeTypeCode.Customer, null).IsLookup);
    }

    [TestMethod]
    public void ParseTable_CustomerLookup_PicksNavigationByTarget()
    {
        var table = MetadataCatalog.ParseTable(JsonNode.Parse(FakeWebApi.Contact)!.AsObject());

        Assert.AreEqual("parentcustomerid_contact", table.NavigationProperty("parentcustomerid", "contact"));
        Assert.AreEqual("parentcustomerid_account", table.NavigationProperty("parentcustomerid", "account"));
        Assert.AreEqual("parentcustomerid_account", table.NavigationProperty("parentcustomerid", string.Empty));
    }

    [TestMethod]
    public void ParseTable_WithoutArrays_IsEmpty()
    {
        var table = MetadataCatalog.ParseTable(JsonNode.Parse("""{"LogicalName":"x","EntitySetName":"xs","PrimaryIdAttribute":"xid"}""")!.AsObject());

        Assert.AreEqual(0, table.Columns.Count);
        Assert.AreEqual(0, table.Lookups.Count);
    }

    [TestMethod]
    public async Task Catalog_LoadsEachTableOnceAndEntitySetsOnce()
    {
        using var fake = new FakeWebApi();
        using var transport = fake.Transport();
        var catalog = new MetadataCatalog(transport);

        var first = await catalog.TableAsync("account", TestContext.CancellationToken);
        var second = await catalog.TableAsync("account", TestContext.CancellationToken);
        var set = await catalog.EntitySetAsync("contact", TestContext.CancellationToken);
        await catalog.EntitySetAsync("lead", TestContext.CancellationToken);

        Assert.AreSame(first, second);
        Assert.AreEqual("contacts", set);
        Assert.AreEqual(2, fake.Requests.Count);
        Assert.AreEqual(
            FakeWebApi.Root + "EntityDefinitions(LogicalName='account')?$select=LogicalName,EntitySetName,PrimaryIdAttribute"
            + "&$expand=Attributes($select=LogicalName,AttributeType,AttributeTypeName),"
            + "ManyToOneRelationships($select=ReferencingAttribute,ReferencedEntity,ReferencingEntityNavigationPropertyName)",
            fake.Requests[0].Url);
        Assert.AreEqual(FakeWebApi.Root + "EntityDefinitions?$select=LogicalName,EntitySetName", fake.Requests[1].Url);
    }

    [TestMethod]
    public async Task Catalog_UnknownEntitySet_Throws()
    {
        using var fake = new FakeWebApi();
        using var transport = fake.Transport();
        var catalog = new MetadataCatalog(transport);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => catalog.EntitySetAsync("nosetentity", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.WebApiTableUnknown, exception.Error.Key);
        Assert.AreEqual("nosetentity", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Catalog_FailedTableLoad_IsRetried()
    {
        using var fake = new FakeWebApi();
        var calls = 0;
        fake.Route(HttpMethod.Get, "EntityDefinitions(LogicalName='lead')", _ => ++calls == 1
            ? FakeWebApi.Response(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"code\":\"0x80040216\",\"message\":\"busy\"}}", "application/json")
            : FakeWebApi.Response(HttpStatusCode.OK, """{"LogicalName":"lead","EntitySetName":"leads","PrimaryIdAttribute":"leadid"}""", "application/json"));
        using var transport = fake.Transport();
        var catalog = new MetadataCatalog(transport);

        await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(() => catalog.TableAsync("lead", TestContext.CancellationToken));
        var table = await catalog.TableAsync("lead", TestContext.CancellationToken);

        Assert.AreEqual("leads", table.EntitySet);
        Assert.AreEqual(2, calls);
    }
}
