// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Writes;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Mcp.Tests.Writes;

[TestClass]
public sealed class WriteToolTests
{
    private const string AccountId = "00000000-0000-0000-0000-0000000000a1";
    private const string ProjectId = "00000000-0000-0000-0000-0000000000b2";
    private const string ContactId = "00000000-0000-0000-0000-0000000000c3";
    private const string Environment = "\"environment\":\"contoso.example.invalid\",\"environmentType\":\"dev\",\"profile\":\"dev\"";

    private static readonly McpSettings AllowWrite = Fixtures.Settings() with { AllowWrite = true };

    private sealed class Harness
    {
        public Harness(McpSettings? settings = null, TimeProvider? time = null, WriteSession? writes = null)
        {
            var resolved = settings ?? AllowWrite;
            Dispatcher = Fixtures.Dispatcher(
                Service,
                resolved,
                Audit,
                connection: Fixtures.Connection(Service, canWrite: true),
                writes: writes ?? Fixtures.Writes(resolved, time),
                time: time);
            Service.RetrieveAsync("account", Guid.Parse(AccountId), Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>())
                .Returns(new Entity("account", Guid.Parse(AccountId)) { ["name"] = "Contoso" });
        }

        public IOrganizationServiceAsync2 Service { get; } = Fixtures.Service();

        public RecordingAuditSink Audit { get; } = new();

        public ToolDispatcher Dispatcher { get; }

        public async Task<CallToolResult> Call(string tool, string json, IConfirmationChannel? channel = null) =>
            await Dispatcher.CallAsync(tool, Fixtures.Args(json), channel ?? NoConfirmationChannel.Instance, CancellationToken.None);

        public async Task<string> Preview(string tool, string json)
        {
            var result = Fixtures.Json(await Call(tool, json));
            return result["confirmationToken"]!.GetValue<string>();
        }

        public async Task<CallToolResult> Confirm(string tool, string json, string token) =>
            await Call(tool, json[..^1] + ",\"confirmationToken\":\"" + token + "\"}");
    }

    private sealed class FixedChannel(ConfirmationAnswer answer) : IConfirmationChannel
    {
        public List<string> Messages { get; } = [];

        public Task<ConfirmationAnswer> AskAsync(string message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(answer);
        }
    }

    private static string WithoutToken(JsonObject result)
    {
        Assert.IsTrue(result.Remove("confirmationToken"));
        Assert.IsTrue(result.Remove("expiresAt"));
        return result.ToJsonString();
    }

    [TestMethod]
    public async Task Create_PreviewThenToken_CreatesOnce()
    {
        var harness = new Harness();
        var newId = Guid.Parse("00000000-0000-0000-0000-0000000000ff");
        harness.Service.CreateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>()).Returns(newId);
        const string args = """{"table":"account","values":{"name":"Contoso","revenue":10,"primarycontactid":null}}""";

        var preview = Fixtures.Json(await harness.Call("create", args));
        var token = preview["confirmationToken"]!.GetValue<string>();
        var expiresAt = DateTimeOffset.Parse(preview["expiresAt"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(
            "{\"status\":\"confirmationRequired\",\"preview\":{\"operation\":\"create\",\"table\":\"account\",\"values\":{\"name\":\"Contoso\",\"revenue\":10,\"primarycontactid\":null},"
            + Environment + "}}",
            WithoutToken(preview));
        Assert.IsTrue(expiresAt > DateTimeOffset.UtcNow.AddMinutes(4) && expiresAt <= DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());

        var executed = await harness.Confirm("create", args, token);

        Assert.AreEqual("{\"status\":\"executed\",\"operation\":\"create\",\"table\":\"account\",\"id\":\"" + newId + "\"}", Fixtures.Text(executed));
        await harness.Service.Received(1).CreateAsync(
            Arg.Is<Entity>(entity => entity.LogicalName == "account" && entity.Id == Guid.Empty && entity.Attributes.Count == 3
                && (string)entity["name"] == "Contoso" && ((Money)entity["revenue"]).Value == 10m && entity["primarycontactid"] == null),
            Arg.Any<CancellationToken>());
        Assert.AreEqual(1, harness.Service.ReceivedCalls().Count());
        var (first, second) = (harness.Audit.Entries[0], harness.Audit.Entries[1]);
        Assert.AreEqual(("create", "ok", "account", "create", null, WriteAudit.Preview, null, 0), (first.Tool, first.Outcome, first.Table, first.Operation, first.RecordId, first.Stage, first.Confirmation, first.Roundtrips));
        CollectionAssert.AreEqual(new[] { "name", "primarycontactid", "revenue" }, first.Columns!.ToArray());
        Assert.AreEqual(("ok", "account", newId, WriteAudit.Execute, WriteTool.ByToken, 1), (second.Outcome, second.Table, second.RecordId, second.Stage, second.Confirmation, second.Roundtrips));
        CollectionAssert.AreEqual(new[] { "name", "primarycontactid", "revenue" }, second.Columns!.ToArray());
    }

    [TestMethod]
    public async Task Update_PreviewReadsTheNameOnce_ConfirmWritesOnce()
    {
        var harness = new Harness();
        const string args = $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"Name":"Fabrikam","statecode":1}}""";

        var preview = Fixtures.Json(await harness.Call("update", args));

        Assert.AreEqual(
            "{\"status\":\"confirmationRequired\",\"preview\":{\"operation\":\"update\",\"table\":\"account\",\"id\":\"" + AccountId
            + "\",\"name\":\"Contoso\",\"values\":{\"name\":\"Fabrikam\",\"statecode\":1}," + Environment + "}}",
            WithoutToken(preview.DeepClone().AsObject()));
        await harness.Service.Received(1).RetrieveAsync(
            "account", Guid.Parse(AccountId), Arg.Is<ColumnSet>(set => !set.AllColumns && set.Columns.SequenceEqual(new[] { "name" })), Arg.Any<CancellationToken>());
        Assert.AreEqual(1, harness.Audit.Entries[0].Roundtrips);
        Assert.AreEqual(Guid.Parse(AccountId), harness.Audit.Entries[0].RecordId);

        var executed = await harness.Confirm("update", args, preview["confirmationToken"]!.GetValue<string>());

        Assert.IsNull(executed.IsError);
        await harness.Service.Received(1).UpdateAsync(
            Arg.Is<Entity>(entity => entity.LogicalName == "account" && entity.Id == Guid.Parse(AccountId)
                && (string)entity["name"] == "Fabrikam" && ((OptionSetValue)entity["statecode"]).Value == 1 && entity.Attributes.Count == 2),
            Arg.Any<CancellationToken>());
        Assert.AreEqual(2, harness.Service.ReceivedCalls().Count());
        Assert.AreEqual(1, harness.Audit.Entries[1].Roundtrips);
        Assert.AreEqual(AccountId, Fixtures.Json(executed)["id"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task Delete_PreviewThenToken_DeletesOnce()
    {
        var harness = new Harness();
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";

        var preview = Fixtures.Json(await harness.Call("delete", args));

        Assert.AreEqual(
            "{\"status\":\"confirmationRequired\",\"preview\":{\"operation\":\"delete\",\"table\":\"account\",\"id\":\"" + AccountId
            + "\",\"name\":\"Contoso\"," + Environment + "}}",
            WithoutToken(preview.DeepClone().AsObject()));

        var executed = await harness.Confirm("delete", args, preview["confirmationToken"]!.GetValue<string>());

        Assert.AreEqual("{\"status\":\"executed\",\"operation\":\"delete\",\"table\":\"account\",\"id\":\"" + AccountId + "\"}", Fixtures.Text(executed));
        await harness.Service.Received(1).DeleteAsync("account", Guid.Parse(AccountId), Arg.Any<CancellationToken>());
        Assert.AreEqual(2, harness.Service.ReceivedCalls().Count());
        Assert.IsNull(harness.Audit.Entries[1].Columns);
        Assert.AreEqual(("delete", Guid.Parse(AccountId)), (harness.Audit.Entries[1].Operation, harness.Audit.Entries[1].RecordId));
    }

    [TestMethod]
    public async Task Delete_DeniedPrimaryName_ReadsNoColumn()
    {
        var harness = new Harness(AllowWrite with { Access = new AccessPolicy([], [], ["account.name"]) });

        var preview = Fixtures.Json(await harness.Call("delete", $$"""{"table":"account","id":"{{AccountId}}"}"""));

        Assert.IsNull(preview["preview"]!["name"]);
        await harness.Service.Received(1).RetrieveAsync(
            "account", Guid.Parse(AccountId), Arg.Is<ColumnSet>(set => !set.AllColumns && set.Columns.Count == 0), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Preview_MissingRecord_IsNotFound()
    {
        var harness = new Harness();
        var fault = new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040217) };
        harness.Service.RetrieveAsync("account", Guid.Parse(ProjectId), Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FaultException<OrganizationServiceFault>(fault));

        var result = await harness.Call("delete", $$"""{"table":"account","id":"{{ProjectId}}"}""");

        Assert.AreEqual("mcp.dataverse.notFound", Fixtures.ErrorCode(result));
        Assert.AreEqual(("delete", "account", Guid.Parse(ProjectId), null), (harness.Audit.Entries[0].Operation, harness.Audit.Entries[0].Table, harness.Audit.Entries[0].RecordId, harness.Audit.Entries[0].Stage));
    }

    [TestMethod]
    public async Task Token_ArgumentOrder_DoesNotMatter()
    {
        var harness = new Harness();
        var token = await harness.Preview("update", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"A","revenue":1}}""");

        var result = await harness.Call("update", $$"""{"confirmationToken":"{{token}}","values":{"revenue":1,"name":"A"},"id":"{{AccountId}}","table":"account"}""");

        Assert.IsNull(result.IsError);
    }

    [TestMethod]
    public async Task Token_Reused_IsRejected()
    {
        var harness = new Harness();
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";
        var token = await harness.Preview("delete", args);
        await harness.Confirm("delete", args, token);

        var again = await harness.Confirm("delete", args, token);

        Assert.AreEqual("mcp.confirmation.used", Fixtures.ErrorCode(again));
        await harness.Service.Received(1).DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Token_TamperedArguments_AreRejectedWithoutAnyCall()
    {
        var harness = new Harness();
        var token = await harness.Preview("update", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"A"}}""");
        harness.Service.ClearReceivedCalls();

        var changedValue = await harness.Confirm("update", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"B"}}""", token);
        var changedId = await harness.Confirm("update", $$$"""{"table":"account","id":"{{{ProjectId}}}","values":{"name":"A"}}""", token);
        var otherTool = await harness.Confirm("delete", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"A"}}""", token);
        var original = await harness.Confirm("update", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"A"}}""", token);

        Assert.AreEqual("mcp.confirmation.invalid", Fixtures.ErrorCode(changedValue));
        Assert.AreEqual("mcp.confirmation.invalid", Fixtures.ErrorCode(changedId));
        Assert.AreEqual("mcp.confirmation.invalid", Fixtures.ErrorCode(otherTool));
        Assert.IsNull(original.IsError);
        Assert.AreEqual(1, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Token_FromAnotherSession_IsRejected()
    {
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";
        var token = await new Harness().Preview("delete", args);
        var other = new Harness();

        var result = await other.Confirm("delete", args, token);

        Assert.AreEqual("mcp.confirmation.invalid", Fixtures.ErrorCode(result));
        Assert.AreEqual(0, other.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Token_Expired_IsRejected()
    {
        var time = new ManualTime();
        var harness = new Harness(time: time);
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";
        var token = await harness.Preview("delete", args);
        time.Advance(TimeSpan.FromMinutes(5));

        var result = await harness.Confirm("delete", args, token);

        Assert.AreEqual("mcp.confirmation.expired", Fixtures.ErrorCode(result));
        await harness.Service.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Token_Garbage_IsRejected()
    {
        var harness = new Harness();

        var result = await harness.Call("delete", $$"""{"table":"account","id":"{{AccountId}}","confirmationToken":"forged"}""");

        Assert.AreEqual("mcp.confirmation.invalid", Fixtures.ErrorCode(result));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Elicitation_Accepted_ExecutesInOneCall()
    {
        var harness = new Harness();
        var channel = new FixedChannel(ConfirmationAnswer.Accepted);

        var result = await harness.Call("delete", $$"""{"table":"account","id":"{{AccountId}}"}""", channel);

        Assert.AreEqual("executed", Fixtures.Json(result)["status"]!.GetValue<string>());
        Assert.AreEqual(
            "Confirm delete on table account in contoso.example.invalid (profile dev). Change set: {\"operation\":\"delete\",\"table\":\"account\",\"id\":\""
            + AccountId + "\",\"name\":\"Contoso\"," + Environment + "}",
            channel.Messages.Single());
        await harness.Service.Received(1).DeleteAsync("account", Guid.Parse(AccountId), Arg.Any<CancellationToken>());
        var entry = harness.Audit.Entries.Single();
        Assert.AreEqual((WriteAudit.Execute, WriteTool.ByElicitation, 2), (entry.Stage, entry.Confirmation, entry.Roundtrips));
    }

    [TestMethod]
    public async Task Elicitation_Declined_WritesNothing()
    {
        var harness = new Harness();

        var result = await harness.Call("delete", $$"""{"table":"account","id":"{{AccountId}}"}""", new FixedChannel(ConfirmationAnswer.Declined));

        Assert.AreEqual("mcp.write.declined", Fixtures.ErrorCode(result));
        await harness.Service.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        var entry = harness.Audit.Entries.Single();
        Assert.AreEqual(("error", WriteAudit.Declined, null), (entry.Outcome, entry.Stage, entry.Confirmation));
    }

    [TestMethod]
    public async Task Elicitation_Unavailable_FallsBackToAToken()
    {
        var harness = new Harness();
        var channel = new FixedChannel(ConfirmationAnswer.Unavailable);

        var result = Fixtures.Json(await harness.Call("delete", $$"""{"table":"account","id":"{{AccountId}}"}""", channel));

        Assert.AreEqual("confirmationRequired", result["status"]!.GetValue<string>());
        Assert.AreEqual(1, channel.Messages.Count);
    }

    [TestMethod]
    public async Task Token_Call_DoesNotAskAgain()
    {
        var harness = new Harness();
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";
        var token = await harness.Preview("delete", args);
        var channel = new FixedChannel(ConfirmationAnswer.Declined);

        var result = await harness.Call("delete", args[..^1] + ",\"confirmationToken\":\"" + token + "\"}", channel);

        Assert.IsNull(result.IsError);
        Assert.AreEqual(0, channel.Messages.Count);
    }

    [TestMethod]
    public async Task RateLimit_CountsExecutedWritesOnly()
    {
        var harness = new Harness(AllowWrite with { WriteRateLimit = 1 });
        const string args = $$"""{"table":"account","id":"{{AccountId}}"}""";
        await harness.Call("delete", args, new FixedChannel(ConfirmationAnswer.Accepted));
        var token = await harness.Preview("delete", args);

        var limited = await harness.Confirm("delete", args, token);

        Assert.AreEqual("mcp.write.rateLimited", Fixtures.ErrorCode(limited));
        Assert.AreEqual(60, Fixtures.Json(limited)["error"]!["retryAfterSeconds"]!.GetValue<int>());
        await harness.Service.Received(1).DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    [DataRow("""{"table":"email","values":{"subject":"x"}}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","values":{"acme_password":"x"}}""", "mcp.access.columnDenied")]
    [DataRow("""{"table":"account","values":{"createdon":"2026-01-01"}}""", "mcp.write.columnReadOnly")]
    [DataRow("""{"table":"account","values":{"statecode":1}}""", "mcp.write.columnReadOnly")]
    [DataRow("""{"table":"account","values":{"nmae":"x"}}""", "mcp.metadata.columnUnknownSuggest")]
    [DataRow("""{"table":"acount","values":{"name":"x"}}""", "mcp.metadata.tableUnknownSuggest")]
    [DataRow("""{"table":"account","values":{"revenue":"x"}}""", "mcp.query.valueTypeMismatch")]
    [DataRow("""{"table":"account","values":{"entityimage":null}}""", "mcp.write.typeNotWritable")]
    [DataRow("""{"table":"account","values":{}}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","values":[]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"values":{"name":"x"}}""", "mcp.tool.argumentMissing")]
    public async Task Create_InvalidArguments_FailBeforeAnyCall(string args, string code)
    {
        var harness = new Harness();

        var result = await harness.Call("create", args);

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
        Assert.IsNull(harness.Audit.Entries.Single().Stage);
    }

    [TestMethod]
    [DataRow("""{"accountid":"00000000-0000-0000-0000-000000000001"}""", "mcp.write.columnReadOnly")]
    [DataRow("""{"versionnumber":1}""", "mcp.write.columnReadOnly")]
    [DataRow("""{"primarycontactid":{"table":"account","id":"00000000-0000-0000-0000-000000000001"}}""", "mcp.query.valueTypeMismatch")]
    public async Task Update_InvalidValues_FailBeforeAnyCall(string values, string code)
    {
        var harness = new Harness();

        var result = await harness.Call("update", $$$"""{"table":"account","id":"{{{AccountId}}}","values":{{{values}}}}""");

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Create_CreateOnlyColumn_IsAllowed()
    {
        var harness = new Harness();

        var result = await harness.Call("create", $$$"""{"table":"account","values":{"accountid":"{{{AccountId}}}"}}""");

        Assert.IsNull(result.IsError);
    }

    [TestMethod]
    public async Task Execute_Failure_IsAuditedWithTheWriteDetails()
    {
        var harness = new Harness();
        var fault = new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040220) };
        harness.Service.UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>()).ThrowsAsync(new FaultException<OrganizationServiceFault>(fault));
        const string args = $$$"""{"table":"account","id":"{{{AccountId}}}","values":{"name":"A"}}""";
        var token = await harness.Preview("update", args);

        var result = await harness.Confirm("update", args, token);

        Assert.AreEqual("mcp.dataverse.accessDenied", Fixtures.ErrorCode(result));
        var entry = harness.Audit.Entries[1];
        Assert.AreEqual(("error", "account", "update", Guid.Parse(AccountId), WriteAudit.Execute, WriteTool.ByToken, 1), (entry.Outcome, entry.Table, entry.Operation, entry.RecordId, entry.Stage, entry.Confirmation, entry.Roundtrips));
        CollectionAssert.AreEqual(new[] { "name" }, entry.Columns!.ToArray());
    }

    [TestMethod]
    public async Task Associate_ManyToMany_PreviewThenToken()
    {
        var harness = new Harness();
        const string args = $$"""{"table":"acme_project","id":"{{ProjectId}}","relationship":"ACME_project_contact","relatedTable":"Contact","relatedId":"{{ContactId}}"}""";

        var preview = Fixtures.Json(await harness.Call("associate", args));

        Assert.AreEqual(
            "{\"status\":\"confirmationRequired\",\"preview\":{\"operation\":\"associate\",\"table\":\"acme_project\",\"id\":\"" + ProjectId
            + "\",\"relationship\":\"acme_project_contact\",\"relatedTable\":\"contact\",\"relatedId\":\"" + ContactId + "\"," + Environment + "}}",
            WithoutToken(preview.DeepClone().AsObject()));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());

        var executed = await harness.Confirm("associate", args, preview["confirmationToken"]!.GetValue<string>());

        Assert.AreEqual("{\"status\":\"executed\",\"operation\":\"associate\",\"table\":\"acme_project\",\"id\":\"" + ProjectId + "\"}", Fixtures.Text(executed));
        await harness.Service.Received(1).AssociateAsync(
            "acme_project",
            Guid.Parse(ProjectId),
            Arg.Is<Relationship>(relationship => relationship.SchemaName == "acme_project_contact" && relationship.PrimaryEntityRole == null),
            Arg.Is<EntityReferenceCollection>(related => related.Count == 1 && related[0].LogicalName == "contact" && related[0].Id == Guid.Parse(ContactId)),
            Arg.Any<CancellationToken>());
        Assert.AreEqual(1, harness.Service.ReceivedCalls().Count());
        Assert.AreEqual((0, 1), (harness.Audit.Entries[0].Roundtrips, harness.Audit.Entries[1].Roundtrips));
    }

    [TestMethod]
    public async Task Preview_ExpiresAtIsIsoUtc()
    {
        var harness = new Harness(time: new ManualTime());

        var preview = Fixtures.Json(await harness.Call("create", """{"table":"account","values":{"name":"x"}}"""));

        Assert.AreEqual("2026-01-01T00:05:00Z", preview["expiresAt"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task Disassociate_SelfReferencing_UsesTheReferencedRole()
    {
        var harness = new Harness();
        const string args = $$"""{"table":"acme_project","id":"{{ProjectId}}","relationship":"acme_project_parent_project","relatedTable":"acme_project","relatedId":"{{ContactId}}"}""";

        var result = await harness.Call("disassociate", args, new FixedChannel(ConfirmationAnswer.Accepted));

        Assert.IsNull(result.IsError);
        await harness.Service.Received(1).DisassociateAsync(
            "acme_project",
            Guid.Parse(ProjectId),
            Arg.Is<Relationship>(relationship => relationship.SchemaName == "acme_project_parent_project" && relationship.PrimaryEntityRole == EntityRole.Referenced),
            Arg.Is<EntityReferenceCollection>(related => related.Single().LogicalName == "acme_project"),
            Arg.Any<CancellationToken>());
        await harness.Service.DidNotReceive().AssociateAsync(default!, default, default!, default!, default);
        Assert.AreEqual(("disassociate", 1), (harness.Audit.Entries.Single().Operation, harness.Audit.Entries.Single().Roundtrips));
    }

    [TestMethod]
    public async Task Associate_OneToMany_ChecksTheLookupColumn()
    {
        const string args = $$"""{"table":"account","id":"{{AccountId}}","relationship":"acme_account_acme_project","relatedTable":"acme_project","relatedId":"{{ProjectId}}"}""";
        var allowed = new Harness();
        var denied = new Harness(AllowWrite with { Access = new AccessPolicy([], [], ["acme_project.acme_accountid"]) });

        var ok = await allowed.Call("associate", args);
        var blocked = await denied.Call("associate", args);

        Assert.IsNull(ok.IsError);
        Assert.AreEqual("mcp.access.columnDenied", Fixtures.ErrorCode(blocked));
    }

    [TestMethod]
    [DataRow("account_primary_contact", "contact", "mcp.write.relationshipUnknown")]
    [DataRow("contact_customer_accounts", "account", "mcp.write.relationshipUnknown")]
    [DataRow("acme_account_acme_project", "contact", "mcp.write.relationshipUnknown")]
    [DataRow("nothing", "contact", "mcp.write.relationshipUnknown")]
    [DataRow("acme_account_acme_project", "email", "mcp.access.tableDenied")]
    public async Task Associate_InvalidRelationship_FailsBeforeAnyCall(string relationship, string relatedTable, string code)
    {
        var harness = new Harness();

        var result = await harness.Call(
            "associate",
            $$"""{"table":"account","id":"{{AccountId}}","relationship":"{{relationship}}","relatedTable":"{{relatedTable}}","relatedId":"{{ProjectId}}"}""");

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, harness.Service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Associate_RelationshipUnknown_NamesTheParts()
    {
        var harness = new Harness();

        var result = await harness.Call(
            "associate",
            $$"""{"table":"account","id":"{{AccountId}}","relationship":"nothing","relatedTable":"contact","relatedId":"{{ProjectId}}"}""");

        Assert.AreEqual(
            "The table account has no one-to-many or many-to-many relationship nothing to table contact. (mcp.write.relationshipUnknown)",
            Fixtures.Json(result)["error"]!["message"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task WriteTool_WithoutWriteAccess_Refuses()
    {
        var tool = new DeleteTool();
        var service = Fixtures.Service();
        service.RetrieveAsync(default!, default, default!, default).ReturnsForAnyArgs(new Entity("account"));
        using var metadata = Fixtures.SnapshotMetadata();
        var reader = new D365Tools.Mcp.Tools.OrganizationServiceReader(service);
        var write = new WriteAccess(reader, Fixtures.Writes(), new FixedChannel(ConfirmationAnswer.Accepted), new WriteAudit());
        var arguments = new D365Tools.Mcp.Tools.ToolArguments(Fixtures.Args($$"""{"table":"account","id":"{{AccountId}}"}"""));
        D365Tools.Mcp.Tools.ToolContext Context(McpSettings settings, EnvironmentType type, bool canWrite, WriteAccess? access) =>
            new(reader, settings, "dev", new D365Tools.Connection.Dataverse.ConnectionCapabilities(type, canWrite), new D365Tools.Mcp.Formatting.RecordFormatter(settings.Access), metadata, access);

        foreach (var context in new[]
        {
            Context(AllowWrite, EnvironmentType.Dev, true, null),
            Context(AllowWrite, EnvironmentType.Dev, false, write),
            Context(Fixtures.Settings(), EnvironmentType.Dev, true, write),
            Context(AllowWrite, EnvironmentType.Prod, true, write),
        })
        {
            var error = await Assert.ThrowsExactlyAsync<D365Tools.Runtime.Errors.D365Exception>(() => tool.ExecuteAsync(arguments, context, CancellationToken.None));
            Assert.AreEqual("mcp.write.notAllowed", error.Error.ErrorCode);
        }

        await tool.ExecuteAsync(arguments, Context(AllowWrite with { AllowProductionWrite = true }, EnvironmentType.Prod, true, write), CancellationToken.None);
        await service.Received(1).DeleteAsync("account", Guid.Parse(AccountId), Arg.Any<CancellationToken>());
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => tool.ExecuteAsync(null!, Context(AllowWrite, EnvironmentType.Dev, true, write), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => tool.ExecuteAsync(arguments, null!, CancellationToken.None));
    }

    [TestMethod]
    public async Task Production_PreviewNamesTheEnvironmentType()
    {
        var service = Fixtures.Service();
        var settings = AllowWrite with { AllowProductionWrite = true };
        var dispatcher = Fixtures.Dispatcher(service, settings, connection: Fixtures.Connection(service, EnvironmentType.Prod, canWrite: true));

        var result = Fixtures.Json(await dispatcher.CallAsync("create", Fixtures.Args("""{"table":"account","values":{"name":"x"}}"""), CancellationToken.None));

        Assert.AreEqual("prod", result["preview"]!["environmentType"]!.GetValue<string>());
    }
}
