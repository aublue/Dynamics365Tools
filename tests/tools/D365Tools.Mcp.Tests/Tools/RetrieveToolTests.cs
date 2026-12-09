// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Mcp.Tests.Tools;

[TestClass]
public sealed class RetrieveToolTests
{
    private const string Id = "00000000-0000-0000-0000-000000000007";

    [TestMethod]
    public async Task Retrieve_ReturnsOnlyRequestedColumns_InOneRoundtrip()
    {
        var service = Fixtures.Service();
        var account = Fixtures.Account(7);
        account["telephone1"] = "not requested";
        service.RetrieveAsync("account", Guid.Parse(Id), Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>()).Returns(account);
        var audit = new RecordingAuditSink();

        var result = await Fixtures.Dispatcher(service, audit: audit).CallAsync(
            "retrieve", Fixtures.Args($$"""{"table":"account","id":"{{Id}}","columns":["name","revenue","name"]}"""), CancellationToken.None);

        const string expected = "{\"table\":\"account\",\"record\":{\"_id\":\"00000000-0000-0000-0000-000000000007\",\"name\":\"Account 007\",\"revenue\":1007}}";
        Assert.AreEqual(expected, Fixtures.Text(result));
        await service.Received(1).RetrieveAsync(
            "account", Guid.Parse(Id), Arg.Is<ColumnSet>(set => !set.AllColumns && set.Columns.SequenceEqual(new[] { "name", "revenue" })), Arg.Any<CancellationToken>());
        Assert.AreEqual(1, service.ReceivedCalls().Count());
        var entry = audit.Entries.Single();
        Assert.AreEqual(("retrieve", "account", 1, 1, false), (entry.Tool, entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    public async Task Retrieve_LongText_IsMarkedTruncated()
    {
        var service = Fixtures.Service();
        var account = new Entity("account", Guid.Parse(Id)) { ["description"] = new string('x', RecordFormatter.MaxTextLength + 10) };
        service.RetrieveAsync(default!, default, default!, default).ReturnsForAnyArgs(account);
        var audit = new RecordingAuditSink();

        var result = Fixtures.Json(await Fixtures.Dispatcher(service, audit: audit).CallAsync(
            "retrieve", Fixtures.Args($$"""{"table":"account","id":"{{Id}}","columns":["description"]}"""), CancellationToken.None));

        Assert.IsTrue(result["truncated"]!.GetValue<bool>());
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task Retrieve_FormattedValues_OnRequest()
    {
        var service = Fixtures.Service();
        var account = Fixtures.Account(7);
        account.FormattedValues["revenue"] = "$1,007.00";
        service.RetrieveAsync(default!, default, default!, default).ReturnsForAnyArgs(account);

        var result = Fixtures.Json(await Fixtures.Dispatcher(service).CallAsync(
            "retrieve", Fixtures.Args($$"""{"table":"account","id":"{{Id}}","columns":["revenue"],"formattedValues":true}"""), CancellationToken.None));

        Assert.AreEqual("$1,007.00", result["record"]![RecordFormatter.FormattedKey]!["revenue"]!.GetValue<string>());
        Assert.IsNull(result["truncated"]);
    }

    [TestMethod]
    [DataRow("""{"table":"email","id":"00000000-0000-0000-0000-000000000007","columns":["subject"]}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","id":"00000000-0000-0000-0000-000000000007","columns":["name","x_password"]}""", "mcp.access.columnDenied")]
    [DataRow("""{"id":"00000000-0000-0000-0000-000000000007","columns":["name"]}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","id":"nope","columns":["name"]}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"table":"account","id":"00000000-0000-0000-0000-000000000007"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"table":"account","id":"00000000-0000-0000-0000-000000000007","columns":["name"],"formattedValues":1}""", "mcp.tool.argumentInvalid")]
    public async Task Retrieve_Rejected_WithoutRoundtrip(string json, string code)
    {
        var service = Fixtures.Service();

        var result = await Fixtures.Dispatcher(service).CallAsync("retrieve", Fixtures.Args(json), CancellationToken.None);

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Retrieve_NotFound_IsMapped()
    {
        var service = Fixtures.Service();
        service.RetrieveAsync(default!, default, default!, default).ThrowsAsyncForAnyArgs(
            new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040217u) }));

        var result = await Fixtures.Dispatcher(service).CallAsync(
            "retrieve", Fixtures.Args($$"""{"table":"account","id":"{{Id}}","columns":["name"]}"""), CancellationToken.None);

        Assert.AreEqual("mcp.dataverse.notFound", Fixtures.ErrorCode(result));
    }

    [TestMethod]
    public async Task WhoAmI_ReturnsIdsAndSessionFacts_InOneRoundtrip()
    {
        var service = Fixtures.Service();
        var response = new WhoAmIResponse();
        response.Results["UserId"] = Guid.Parse("00000000-0000-0000-0000-000000000001");
        response.Results["BusinessUnitId"] = Guid.Parse("00000000-0000-0000-0000-000000000002");
        response.Results["OrganizationId"] = Guid.Parse("00000000-0000-0000-0000-000000000003");
        service.ExecuteAsync(Arg.Is<OrganizationRequest>(request => request is WhoAmIRequest), Arg.Any<CancellationToken>()).Returns(response);
        var audit = new RecordingAuditSink();

        var result = await Fixtures.Dispatcher(service, audit: audit).CallAsync("whoami", null, CancellationToken.None);

        Assert.AreEqual(
            "{\"userId\":\"00000000-0000-0000-0000-000000000001\",\"businessUnitId\":\"00000000-0000-0000-0000-000000000002\","
            + "\"organizationId\":\"00000000-0000-0000-0000-000000000003\",\"profile\":\"dev\",\"environmentType\":\"dev\",\"canWrite\":false}",
            Fixtures.Text(result));
        Assert.AreEqual(1, service.ReceivedCalls().Count());
        Assert.AreEqual(1, audit.Entries.Single().Roundtrips);
    }
}
