// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class LiveMetadataMapperTests
{
    [TestMethod]
    [DataRow(AttributeTypeCode.String, "string")]
    [DataRow(AttributeTypeCode.Memo, "memo")]
    [DataRow(AttributeTypeCode.Integer, "integer")]
    [DataRow(AttributeTypeCode.BigInt, "bigInt")]
    [DataRow(AttributeTypeCode.Decimal, "decimal")]
    [DataRow(AttributeTypeCode.Double, "double")]
    [DataRow(AttributeTypeCode.Money, "money")]
    [DataRow(AttributeTypeCode.Boolean, "boolean")]
    [DataRow(AttributeTypeCode.DateTime, "dateTime")]
    [DataRow(AttributeTypeCode.Lookup, "lookup")]
    [DataRow(AttributeTypeCode.Customer, "customer")]
    [DataRow(AttributeTypeCode.Owner, "owner")]
    [DataRow(AttributeTypeCode.Picklist, "picklist")]
    [DataRow(AttributeTypeCode.State, "state")]
    [DataRow(AttributeTypeCode.Status, "status")]
    [DataRow(AttributeTypeCode.Uniqueidentifier, "uniqueIdentifier")]
    [DataRow(AttributeTypeCode.PartyList, "partyList")]
    [DataRow(AttributeTypeCode.EntityName, "entityName")]
    [DataRow(AttributeTypeCode.Virtual, "virtual")]
    public void TypeName_UsesSnapshotNamesOrCamelCase(AttributeTypeCode code, string expected) =>
        Assert.AreEqual(expected, LiveMetadataMapper.TypeName(SdkMetadata.Column("x", code)));

    [TestMethod]
    [DataRow("MultiSelectPicklistType", "multiSelect")]
    [DataRow("ImageType", "image")]
    [DataRow("FileType", "file")]
    [DataRow("StringType", "virtual")]
    public void TypeName_TellsVirtualColumnsApart(string typeName, string expected)
    {
        var column = SdkMetadata.Column("x", AttributeTypeCode.Virtual).With(nameof(AttributeMetadata.AttributeTypeName), Display(typeName));

        Assert.AreEqual(expected, LiveMetadataMapper.TypeName(column));
    }

    private static AttributeTypeDisplayName Display(string name)
    {
        var type = typeof(AttributeTypeDisplayName);
        return (AttributeTypeDisplayName)(type.GetField(name)?.GetValue(null) ?? type.GetProperty(name)!.GetValue(null))!;
    }

    [TestMethod]
    public void TypeName_WithoutType_IsVirtual() =>
        Assert.AreEqual("virtual", LiveMetadataMapper.TypeName(new AttributeMetadata { LogicalName = "x" }));

    [TestMethod]
    public void Text_PrefersTheUsersLabel_ThenEnglish_ThenTheFirst()
    {
        var german = new Label();
        german.LocalizedLabels.Add(new LocalizedLabel("Firma", 1031));
        var both = new Label();
        both.LocalizedLabels.Add(new LocalizedLabel("Firma", 1031));
        both.LocalizedLabels.Add(new LocalizedLabel("Account", 1033));
        var user = new Label { UserLocalizedLabel = new LocalizedLabel("Konto", 1031) };
        user.LocalizedLabels.Add(new LocalizedLabel("Account", 1033));

        Assert.AreEqual("Firma", LiveMetadataMapper.Text(german));
        Assert.AreEqual("Account", LiveMetadataMapper.Text(both));
        Assert.AreEqual("Konto", LiveMetadataMapper.Text(user));
        Assert.IsNull(LiveMetadataMapper.Text(new Label()));
        Assert.IsNull(LiveMetadataMapper.Text(null));
    }

    [TestMethod]
    [DataRow(AttributeRequiredLevel.None, null)]
    [DataRow(AttributeRequiredLevel.Recommended, "recommended")]
    [DataRow(AttributeRequiredLevel.ApplicationRequired, "applicationRequired")]
    [DataRow(AttributeRequiredLevel.SystemRequired, "systemRequired")]
    public void Column_MapsRequiredLevels(AttributeRequiredLevel level, string? expected)
    {
        var column = SdkMetadata.Column("x", AttributeTypeCode.String);
        column.RequiredLevel = new AttributeRequiredLevelManagedProperty(level);

        Assert.AreEqual(expected, LiveMetadataMapper.Column(column).Required);
        Assert.IsNull(LiveMetadataMapper.Column(SdkMetadata.Column("x", AttributeTypeCode.String)).Required);
    }

    [TestMethod]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(true, false, false)]
    [DataRow(null, null, false)]
    public void Column_IsReadOnlyWhenNeitherCreateNorUpdateMaySetIt(bool? create, bool? update, bool expected)
    {
        var column = SdkMetadata.Column("x", AttributeTypeCode.String);
        column.IsValidForCreate = create;
        column.IsValidForUpdate = update;

        Assert.AreEqual(expected, LiveMetadataMapper.Column(column).ReadOnly);
    }

    [TestMethod]
    [DataRow(false, false, true, true)]
    [DataRow(false, true, true, false)]
    [DataRow(true, false, false, true)]
    [DataRow(null, null, false, false)]
    public void Column_KnowsWhetherCreateAndUpdateMaySetIt(bool? create, bool? update, bool noCreate, bool noUpdate)
    {
        var column = SdkMetadata.Column("x", AttributeTypeCode.String);
        column.IsValidForCreate = create;
        column.IsValidForUpdate = update;

        var mapped = LiveMetadataMapper.Column(column);

        Assert.AreEqual((noCreate, noUpdate), (mapped.NoCreate, mapped.NoUpdate));
    }

    [TestMethod]
    public void Column_MapsLookupTargetsAndChoices()
    {
        var lookup = new LookupAttributeMetadata { LogicalName = "parentcustomerid", Targets = ["account", "contact"] }
            .With(nameof(AttributeMetadata.AttributeType), AttributeTypeCode.Customer);
        var options = new OptionMetadataCollection([new OptionMetadata(SdkMetadata.Label("Low"), 1), new OptionMetadata(SdkMetadata.Label("No value"), null)]);
        var local = new PicklistAttributeMetadata { LogicalName = "industrycode", OptionSet = new OptionSetMetadata(options) { Name = "account_industrycode", IsGlobal = false } };
        var global = new PicklistAttributeMetadata { LogicalName = "acme_priority", OptionSet = new OptionSetMetadata(options) { Name = "acme_priority", IsGlobal = true } };
        var id = Guid.Parse("00000000-0000-0000-0000-000000000009");

        var mappedLookup = LiveMetadataMapper.Column(lookup.With(nameof(AttributeMetadata.MetadataId), id));
        var mappedLocal = LiveMetadataMapper.Column(local);
        var mappedGlobal = LiveMetadataMapper.Column(global);

        Assert.AreEqual(("customer", id), (mappedLookup.Type, mappedLookup.Id));
        CollectionAssert.AreEqual(new[] { "account", "contact" }, mappedLookup.Targets!.ToArray());
        Assert.IsNull(mappedLookup.Options);
        Assert.IsNull(mappedLocal.OptionSet);
        Assert.AreEqual(new ChoiceOption(1, "Low"), mappedLocal.Options!.Single());
        Assert.AreEqual("acme_priority", mappedGlobal.OptionSet);
        Assert.IsNull(LiveMetadataMapper.Column(new PicklistAttributeMetadata { LogicalName = "x" }).Options);
    }

    [TestMethod]
    public void Table_MapsNamesKeysAndRelationships()
    {
        var entity = SdkMetadata.Entity("acme_project", null, SdkMetadata.Column("acme_name", AttributeTypeCode.String), SdkMetadata.Column("acme_budget", AttributeTypeCode.Money))
            .With(nameof(EntityMetadata.PrimaryIdAttribute), "acme_projectid")
            .With(nameof(EntityMetadata.PrimaryNameAttribute), "acme_name")
            .With(nameof(EntityMetadata.OneToManyRelationships), new[] { new OneToManyRelationshipMetadata { SchemaName = "one", ReferencingEntity = "task", ReferencingAttribute = "regardingobjectid" } })
            .With(nameof(EntityMetadata.ManyToOneRelationships), new[] { new OneToManyRelationshipMetadata { SchemaName = "many", ReferencedEntity = "account", ReferencingAttribute = "acme_accountid" } })
            .With(nameof(EntityMetadata.ManyToManyRelationships), new[]
            {
                new ManyToManyRelationshipMetadata { SchemaName = "nn1", Entity1LogicalName = "ACME_PROJECT", Entity2LogicalName = "contact" },
                new ManyToManyRelationshipMetadata { SchemaName = "nn2", Entity1LogicalName = "team", Entity2LogicalName = "acme_project" },
            });
        entity.EntitySetName = "acme_projects";

        var table = LiveMetadataMapper.Table(entity);

        Assert.AreEqual(("acme_project", "acme_project label", "acme_projects", "acme_projectid", "acme_name"), (table.Name, table.DisplayName, table.EntitySet, table.PrimaryId, table.PrimaryName));
        CollectionAssert.AreEqual(new[] { "acme_budget", "acme_name" }, table.Columns.Select(column => column.Name).ToArray());
        Assert.AreEqual(0, table.Keys.Count);
        CollectionAssert.AreEqual(
            new[]
            {
                new RelationshipInfo("one", "oneToMany", "task", "regardingobjectid"),
                new RelationshipInfo("many", "manyToOne", "account", "acme_accountid"),
                new RelationshipInfo("nn1", "manyToMany", "contact", null),
                new RelationshipInfo("nn2", "manyToMany", "team", null),
            },
            table.Relationships.ToArray());
    }

    [TestMethod]
    public void Table_KeyWithoutColumns_HasAnEmptyColumnList()
    {
        var entity = new EntityMetadata { LogicalName = "account" }
            .With(nameof(EntityMetadata.Keys), new[] { new EntityKeyMetadata { LogicalName = "acme_key" } });

        Assert.AreEqual(0, LiveMetadataMapper.Table(entity).Keys.Single().Columns.Count);
    }

    [TestMethod]
    public void Table_WithoutCollections_IsEmpty()
    {
        var table = LiveMetadataMapper.Table(new EntityMetadata { LogicalName = "account" });

        Assert.AreEqual((0, 0, 0), (table.Columns.Count, table.Keys.Count, table.Relationships.Count));
        Assert.IsNull(table.DisplayName);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => LiveMetadataMapper.Table(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => LiveMetadataMapper.Column(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => LiveMetadataMapper.ChoiceSet(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => LiveMetadataMapper.TypeName(null!));
    }
}
