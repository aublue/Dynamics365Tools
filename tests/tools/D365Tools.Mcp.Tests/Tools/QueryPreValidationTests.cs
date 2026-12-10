// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Tools;

/// <summary>Queries are checked against the metadata before any data roundtrip.</summary>
[TestClass]
public sealed class QueryPreValidationTests
{
    private const string Id = "00000000-0000-0000-0000-000000000007";

    private static async Task<(JsonObject Json, IOrganizationServiceAsync2 Service, RecordingAuditSink Audit)> Call(
        string tool, string arguments, bool validate = true, MetadataCache? metadata = null, IOrganizationServiceAsync2? service = null)
    {
        service ??= Fixtures.Service();
        Fixtures.ReturnPages(service, Fixtures.Page([Fixtures.Account(1)]));
        service.RetrieveAsync(default!, default, default!, default).ReturnsForAnyArgs(Fixtures.Account(7));
        var audit = new RecordingAuditSink();
        var result = await Fixtures.Dispatcher(service, Fixtures.Settings(validate: validate), audit, metadata).CallAsync(tool, Fixtures.Args(arguments), CancellationToken.None);
        return (Fixtures.Json(result), service, audit);
    }

    private static async Task AssertNoDataRoundtrip(IOrganizationServiceAsync2 service)
    {
        await service.DidNotReceiveWithAnyArgs().RetrieveMultipleAsync(default!, default);
        await service.DidNotReceiveWithAnyArgs().RetrieveAsync(default!, default, default!, default);
    }

    [TestMethod]
    public async Task CompactQuery_ColumnTypo_FailsWithSuggestion_WithoutAnyRoundtrip()
    {
        var (json, service, audit) = await Call("retrieve_multiple", """{"table":"account","columns":["nmae","revenue"]}""");

        Assert.AreEqual(
            """{"error":{"code":"mcp.metadata.columnUnknownSuggest","message":"The column nmae does not exist in table account. Did you mean name? (mcp.metadata.columnUnknownSuggest)","suggestions":["name"]}}""",
            json.ToJsonString());
        Assert.AreEqual(0, service.ReceivedCalls().Count());
        Assert.AreEqual((0, "mcp.metadata.columnUnknownSuggest"), (audit.Entries.Single().Roundtrips, audit.Entries.Single().Error));
    }

    [TestMethod]
    public async Task FetchXml_TableTypo_FailsWithSuggestion_WithoutAnyRoundtrip()
    {
        var (json, service, _) = await Call("retrieve_multiple", """{"fetchXml":"<fetch><entity name='contct'><attribute name='fullname'/></entity></fetch>"}""");

        Assert.AreEqual("mcp.metadata.tableUnknownSuggest", json["error"]!["code"]!.GetValue<string>());
        Assert.AreEqual("""["contact"]""", json["error"]!["suggestions"]!.ToJsonString());
        Assert.AreEqual(0, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Filter_OperatorOrValueThatDoesNotFit_FailsWithoutAnyRoundtrip()
    {
        var (like, service, _) = await Call("retrieve_multiple", """{"table":"account","columns":["name"],"filter":[{"column":"revenue","operator":"like","value":"1%"}]}""");
        var (value, other, _) = await Call("retrieve_multiple", """{"table":"account","columns":["name"],"filter":[{"column":"statecode","value":"active"}]}""");

        Assert.AreEqual("mcp.query.operatorTypeMismatch", like["error"]!["code"]!.GetValue<string>());
        Assert.AreEqual("mcp.query.valueTypeMismatch", value["error"]!["code"]!.GetValue<string>());
        Assert.IsFalse(like["error"]!.AsObject().ContainsKey("suggestions"));
        Assert.AreEqual(0, service.ReceivedCalls().Count() + other.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task SeveralSuggestions_AreListedSeparately()
    {
        var table = new TableInfo { Name = "account", Columns = [new ColumnInfo { Name = "name1", Type = "string" }, new ColumnInfo { Name = "name2", Type = "string" }] };
        var source = Substitute.For<IMetadataSource>();
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(new IndexLoad(new MetadataIndex([table], null), null));
        using var metadata = new MetadataCache(source, TimeSpan.FromMinutes(1), TimeProvider.System);

        var (json, _, _) = await Call("retrieve_multiple", """{"table":"account","columns":["name3"]}""", metadata: metadata);

        Assert.AreEqual("""["name1","name2"]""", json["error"]!["suggestions"]!.ToJsonString());
        StringAssert.Contains(json["error"]!["message"]!.GetValue<string>(), "Did you mean name1, name2?");
    }

    [TestMethod]
    public async Task UnknownColumnWithoutSimilarNames_HasNoSuggestions()
    {
        var (json, _, _) = await Call("retrieve_multiple", """{"table":"account","columns":["zzzzzzzz"]}""");

        Assert.AreEqual("""{"code":"mcp.metadata.columnUnknown","message":"The column zzzzzzzz does not exist in table account. (mcp.metadata.columnUnknown)"}""", json["error"]!.ToJsonString());
    }

    [TestMethod]
    public async Task ValidQuery_RunsWithOneRoundtrip()
    {
        var (json, service, audit) = await Call("retrieve_multiple", """{"table":"account","columns":["name"],"filter":[{"column":"statecode","value":0}]}""");

        Assert.IsFalse(json.ContainsKey("error"));
        Assert.AreEqual(1, service.ReceivedCalls().Count());
        Assert.AreEqual(1, audit.Entries.Single().Roundtrips);
    }

    [TestMethod]
    public async Task Retrieve_ColumnTypo_FailsWithoutAnyRoundtrip()
    {
        var (json, service, _) = await Call("retrieve", $$"""{"table":"account","id":"{{Id}}","columns":["name","revenu"]}""");
        var (table, other, _) = await Call("retrieve", $$"""{"table":"acount","id":"{{Id}}","columns":["name"]}""");
        var (valid, third, _) = await Call("retrieve", $$"""{"table":"account","id":"{{Id}}","columns":["name"]}""");

        Assert.AreEqual("""["revenue"]""", json["error"]!["suggestions"]!.ToJsonString());
        Assert.AreEqual("mcp.metadata.tableUnknownSuggest", table["error"]!["code"]!.GetValue<string>());
        await AssertNoDataRoundtrip(service);
        await AssertNoDataRoundtrip(other);
        Assert.IsFalse(valid.ContainsKey("error"));
        Assert.AreEqual(1, third.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task ValidationSwitchedOff_LeavesTheCheckToDataverse()
    {
        var (_, multiple, _) = await Call("retrieve_multiple", """{"table":"account","columns":["nmae"]}""", validate: false);
        var (_, single, _) = await Call("retrieve", $$"""{"table":"account","id":"{{Id}}","columns":["nmae"]}""", validate: false);

        Assert.AreEqual(1, multiple.ReceivedCalls().Count());
        Assert.AreEqual(1, single.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task LiveMetadata_TypoCostsOneMetadataCall_AndNoDataRoundtrip()
    {
        var service = Fixtures.Service();
        var entity = SdkMetadata.Entity("account", null, SdkMetadata.Column("name", AttributeTypeCode.String));
        var collection = new EntityMetadataCollection { entity };
        service.ExecuteAsync(Arg.Any<RetrieveMetadataChangesRequest>(), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("EntityMetadata", collection), ("ServerVersionStamp", "s1")));
        using var metadata = new MetadataCache(new LiveMetadataSource(), TimeSpan.FromMinutes(15), TimeProvider.System);

        var (json, _, audit) = await Call("retrieve_multiple", """{"table":"account","columns":["nmae"]}""", metadata: metadata, service: service);
        var (again, _, secondAudit) = await Call("retrieve_multiple", """{"table":"account","columns":["nmae"]}""", metadata: metadata, service: service);

        Assert.AreEqual("""["name"]""", json["error"]!["suggestions"]!.ToJsonString());
        Assert.AreEqual(json.ToJsonString(), again.ToJsonString());
        Assert.AreEqual((1, 0), (audit.Entries.Single().Roundtrips, secondAudit.Entries.Single().Roundtrips));
        await service.DidNotReceiveWithAnyArgs().RetrieveMultipleAsync(default!, default);
        await service.Received(1).ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task LiveMetadata_TableDescriptionAndChoiceAreOneCallEach()
    {
        var service = Fixtures.Service();
        var collection = new EntityMetadataCollection { SdkMetadata.Entity("account") };
        service.ExecuteAsync(Arg.Any<RetrieveMetadataChangesRequest>(), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("EntityMetadata", collection), ("ServerVersionStamp", "s1")));
        service.ExecuteAsync(Arg.Any<RetrieveEntityRequest>(), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("EntityMetadata", SdkMetadata.Entity("account", null, SdkMetadata.Column("name", AttributeTypeCode.String)))));
        service.ExecuteAsync(Arg.Any<RetrieveOptionSetRequest>(), Arg.Any<CancellationToken>())
            .Returns(SdkMetadata.Response(("OptionSetMetadata", new OptionSetMetadata { Name = "acme_priority" })));
        using var metadata = new MetadataCache(new LiveMetadataSource(), TimeSpan.FromMinutes(15), TimeProvider.System);
        var audit = new RecordingAuditSink();
        var dispatcher = Fixtures.Dispatcher(service, Fixtures.AllToolsets(), audit, metadata);

        await dispatcher.CallAsync("describe_table", Fixtures.Args("""{"table":"account"}"""), CancellationToken.None);
        await dispatcher.CallAsync("describe_table", Fixtures.Args("""{"table":"account"}"""), CancellationToken.None);
        await dispatcher.CallAsync("list_choices", Fixtures.Args("""{"optionSet":"acme_priority"}"""), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, audit.Entries.Select(entry => entry.Roundtrips).ToArray());
        CollectionAssert.AreEqual(new[] { "ok", "ok", "ok" }, audit.Entries.Select(entry => entry.Outcome).ToArray());
    }
}
