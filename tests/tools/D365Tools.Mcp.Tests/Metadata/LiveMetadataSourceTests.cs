// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Mcp.Tests.Metadata;

/// <summary>Live metadata against substituted responses; the request shapes are what Dataverse documents.</summary>
[TestClass]
public sealed class LiveMetadataSourceTests
{
    private static readonly Guid AccountId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid LeadId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid ContactId = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid NameId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid RevenueId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");

    private static OrganizationResponse Changes(string stamp, DeletedMetadataCollection? deleted, params EntityMetadata[] entities)
    {
        var collection = new EntityMetadataCollection();
        collection.AddRange(entities);
        var response = SdkMetadata.Response(("EntityMetadata", collection), ("ServerVersionStamp", stamp));
        if (deleted is not null)
        {
            response.Results["DeletedMetadata"] = deleted;
        }

        return response;
    }

    private static readonly Guid TaskSubjectId = Guid.Parse("00000000-0000-0000-0000-0000000000c3");

    private static DataCollection<Guid> Ids(params Guid[] values)
    {
        var ids = new DataCollection<Guid>(values.Length);
        foreach (var id in values)
        {
            ids.Add(id);
        }

        return ids;
    }

    private static FaultException<OrganizationServiceFault> Fault(int code) => new(new OrganizationServiceFault { ErrorCode = code });

    [TestMethod]
    public async Task FullLoad_AsksOnlyForNamesAndTypes_AndSkipsChildColumns()
    {
        var reader = Substitute.For<IDataverseReader>();
        var child = SdkMetadata.Column("primarycontactidname", AttributeTypeCode.String).With(nameof(AttributeMetadata.AttributeOf), "primarycontactid");
        var account = SdkMetadata.Entity("account", AccountId, SdkMetadata.Column("name", AttributeTypeCode.String), child);
        reader.RetrieveMetadataChangesAsync(default!, default).ReturnsForAnyArgs(Changes("s1", null, account, SdkMetadata.Entity("contact")));

        var load = await new LiveMetadataSource().LoadIndexAsync(reader, new MetadataIndex([], null), CancellationToken.None);

        Assert.IsNull(load.ChangedTables);
        Assert.AreEqual("s1", load.Index.VersionStamp);
        CollectionAssert.AreEqual(new[] { "account", "contact" }, load.Index.Tables.Select(table => table.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "name" }, load.Index.Table("account")!.Columns.Select(column => column.Name).ToArray());
        var request = (RetrieveMetadataChangesRequest)reader.ReceivedCalls().Single().GetArguments()[0]!;
        Assert.IsNull(request.ClientVersionStamp);
        Assert.AreEqual(DeletedMetadataFilters.Entity | DeletedMetadataFilters.Attribute, request.DeletedMetadataFilters);
        CollectionAssert.AreEqual(
            new[] { "LogicalName", "DisplayName", "EntitySetName", "PrimaryIdAttribute", "PrimaryNameAttribute", "Attributes" },
            request.Query.Properties.PropertyNames.ToArray());
        CollectionAssert.AreEqual(
            new[] { "LogicalName", "DisplayName", "AttributeType", "AttributeTypeName", "AttributeOf" },
            request.Query.AttributeQuery.Properties.PropertyNames.ToArray());
    }

    [TestMethod]
    public async Task FullLoad_ResponseWithoutContent_IsAnEmptyIndexWithoutStamp()
    {
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(default!, default).ReturnsForAnyArgs(new OrganizationResponse());

        var load = await new LiveMetadataSource().LoadIndexAsync(reader, null, CancellationToken.None);

        Assert.AreEqual(0, load.Index.Tables.Count);
        Assert.IsNull(load.Index.VersionStamp);
    }

    [TestMethod]
    public async Task Delta_MergesChangesAndAppliesDeletions()
    {
        var previous = new MetadataIndex(
        [
            new TableInfo
            {
                Name = "account",
                DisplayName = "Account",
                EntitySet = "accounts",
                PrimaryId = "accountid",
                PrimaryName = "name",
                Id = AccountId,
                Columns = [new ColumnInfo { Name = "name", Type = "string", Id = NameId }, new ColumnInfo { Name = "revenue", Type = "money", Id = RevenueId }],
            },
            new TableInfo { Name = "contact", Id = ContactId, Columns = [new ColumnInfo { Name = "fullname", Type = "string" }] },
            new TableInfo { Name = "lead", Id = LeadId },
            new TableInfo { Name = "task", Columns = [new ColumnInfo { Name = "subject", Type = "string", Id = TaskSubjectId }, new ColumnInfo { Name = "other", Type = "string" }] },
        ], "s1");
        var changedAccount = new EntityMetadata { LogicalName = "account" }
            .With(nameof(EntityMetadata.Attributes), new[] { SdkMetadata.Column("name", AttributeTypeCode.Memo, NameId), SdkMetadata.Column("description", AttributeTypeCode.Memo) });
        var deleted = new DeletedMetadataCollection
        {
            { DeletedMetadataFilters.Entity, Ids(LeadId) },
            { DeletedMetadataFilters.Attribute, Ids(RevenueId, TaskSubjectId) },
        };
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(default!, default).ReturnsForAnyArgs(Changes("s2", deleted, changedAccount, SdkMetadata.Entity("acme_new")));

        var load = await new LiveMetadataSource().LoadIndexAsync(reader, previous, CancellationToken.None);

        var request = (RetrieveMetadataChangesRequest)reader.ReceivedCalls().Single().GetArguments()[0]!;
        Assert.AreEqual("s1", request.ClientVersionStamp);
        Assert.AreEqual("s2", load.Index.VersionStamp);
        CollectionAssert.AreEquivalent(new[] { "account", "acme_new", "lead", "task" }, load.ChangedTables!.ToArray());
        CollectionAssert.AreEqual(new[] { "account", "acme_new", "contact", "task" }, load.Index.Tables.Select(table => table.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "other" }, load.Index.Table("task")!.Columns.Select(column => column.Name).ToArray());
        var account = load.Index.Table("account")!;
        Assert.AreEqual(("Account", "accounts", "accountid", "name", AccountId), (account.DisplayName, account.EntitySet, account.PrimaryId, account.PrimaryName, account.Id));
        CollectionAssert.AreEqual(new[] { "description", "name" }, account.Columns.Select(column => column.Name).ToArray());
        Assert.AreEqual("memo", account.Column("name")!.Type);
        Assert.AreSame(previous.Table("contact"), load.Index.Table("contact"));
    }

    [TestMethod]
    public async Task Delta_UpdatedTablePropertiesReplaceTheOldOnes()
    {
        var previous = new MetadataIndex([new TableInfo { Name = "account", DisplayName = "Old", EntitySet = "olds", PrimaryId = "oldid", PrimaryName = "oldname", Id = LeadId }], "s1");
        var update = SdkMetadata.Entity("account", AccountId)
            .With(nameof(EntityMetadata.PrimaryIdAttribute), "accountid")
            .With(nameof(EntityMetadata.PrimaryNameAttribute), "name");
        update.EntitySetName = "accounts";
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(default!, default).ReturnsForAnyArgs(Changes("s2", new DeletedMetadataCollection(), update));

        var account = (await new LiveMetadataSource().LoadIndexAsync(reader, previous, CancellationToken.None)).Index.Table("account")!;

        Assert.AreEqual(("account label", "accounts", "accountid", "name", AccountId), (account.DisplayName, account.EntitySet, account.PrimaryId, account.PrimaryName, account.Id));
    }

    [TestMethod]
    public async Task Delta_ExpiredStamp_FallsBackToAFullLoad()
    {
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(Arg.Is<RetrieveMetadataChangesRequest>(request => request.ClientVersionStamp == "old"), Arg.Any<CancellationToken>())
            .ThrowsAsync(Fault(LiveMetadataSource.ExpiredVersionStamp));
        reader.RetrieveMetadataChangesAsync(Arg.Is<RetrieveMetadataChangesRequest>(request => request.ClientVersionStamp == null), Arg.Any<CancellationToken>())
            .Returns(Changes("new", null, SdkMetadata.Entity("account")));

        var load = await new LiveMetadataSource().LoadIndexAsync(reader, new MetadataIndex([new TableInfo { Name = "lead" }], "old"), CancellationToken.None);

        Assert.IsNull(load.ChangedTables);
        Assert.AreEqual("new", load.Index.VersionStamp);
        CollectionAssert.AreEqual(new[] { "account" }, load.Index.Tables.Select(table => table.Name).ToArray());
        Assert.AreEqual(2, reader.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Delta_OtherFaults_AreNotSwallowed()
    {
        var reader = Substitute.For<IDataverseReader>();
        reader.RetrieveMetadataChangesAsync(default!, default).ThrowsAsyncForAnyArgs(Fault(unchecked((int)0x80072322)));

        await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => new LiveMetadataSource().LoadIndexAsync(reader, new MetadataIndex([], "old"), CancellationToken.None));
        Assert.AreEqual(1, reader.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task LoadTable_RetrievesEntityColumnsAndRelationships()
    {
        var reader = Substitute.For<IDataverseReader>();
        var entity = SdkMetadata.Entity("account", AccountId, SdkMetadata.Column("name", AttributeTypeCode.String))
            .With(nameof(EntityMetadata.Keys), new[] { new EntityKeyMetadata { LogicalName = "acme_key", KeyAttributes = ["name"] } });
        reader.RetrieveEntityAsync(default!, default).ReturnsForAnyArgs(SdkMetadata.Response(("EntityMetadata", entity)));

        var table = await new LiveMetadataSource().LoadTableAsync(reader, "account", CancellationToken.None);

        var request = (RetrieveEntityRequest)reader.ReceivedCalls().Single().GetArguments()[0]!;
        Assert.AreEqual("account", request.LogicalName);
        Assert.AreEqual(EntityFilters.Entity | EntityFilters.Attributes | EntityFilters.Relationships, request.EntityFilters);
        Assert.AreEqual(new KeyInfo("acme_key", ["name"]).Name, table.Keys.Single().Name);
        CollectionAssert.AreEqual(new[] { "name" }, table.Keys.Single().Columns.ToArray());
    }

    [TestMethod]
    public async Task LoadChoiceSet_MapsGlobalChoicesAndTreatsMissingOnesAsNull()
    {
        var reader = Substitute.For<IDataverseReader>();
        var optionSet = new OptionSetMetadata(new OptionMetadataCollection([new OptionMetadata(SdkMetadata.Label("Low"), 1)]))
        {
            Name = "acme_priority",
            DisplayName = SdkMetadata.Label("Priority"),
        };
        reader.RetrieveOptionSetAsync(Arg.Is<RetrieveOptionSetRequest>(request => request.Name == "acme_priority"), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("OptionSetMetadata", optionSet)));
        reader.RetrieveOptionSetAsync(Arg.Is<RetrieveOptionSetRequest>(request => request.Name == "boolean"), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("OptionSetMetadata", new BooleanOptionSetMetadata())));
        reader.RetrieveOptionSetAsync(Arg.Is<RetrieveOptionSetRequest>(request => request.Name == "missing"), Arg.Any<CancellationToken>())
            .ThrowsAsync(Fault(LiveMetadataSource.DoesNotExist));
        reader.RetrieveOptionSetAsync(Arg.Is<RetrieveOptionSetRequest>(request => request.Name == "throttled"), Arg.Any<CancellationToken>())
            .ThrowsAsync(Fault(unchecked((int)0x80072322)));
        var source = new LiveMetadataSource();

        var choice = await source.LoadChoiceSetAsync(reader, "acme_priority", CancellationToken.None);

        Assert.AreEqual(("acme_priority", "Priority"), (choice!.Name, choice.DisplayName));
        Assert.AreEqual(new ChoiceOption(1, "Low"), choice.Options.Single());
        Assert.IsNull(await source.LoadChoiceSetAsync(reader, "boolean", CancellationToken.None));
        Assert.IsNull(await source.LoadChoiceSetAsync(reader, "missing", CancellationToken.None));
        await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(() => source.LoadChoiceSetAsync(reader, "throttled", CancellationToken.None));
    }

    [TestMethod]
    public void FaultCode_ReadsDataverseFaultsOnly()
    {
        Assert.AreEqual(42, LiveMetadataSource.FaultCode(Fault(42)));
        Assert.IsNull(LiveMetadataSource.FaultCode(new FaultException<OrganizationServiceFault>(null!)));
        Assert.AreEqual(LiveMetadataSource.DoesNotExist, LiveMetadataSource.FaultCode(new DataverseOperationException("x") { HResult = LiveMetadataSource.DoesNotExist }));
        Assert.IsNull(LiveMetadataSource.FaultCode(new InvalidOperationException()));
    }

    [TestMethod]
    public async Task Arguments_AreChecked()
    {
        var source = new LiveMetadataSource();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => source.LoadIndexAsync(null!, null, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => source.LoadTableAsync(null!, "account", CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => source.LoadChoiceSetAsync(null!, "x", CancellationToken.None));
    }
}
