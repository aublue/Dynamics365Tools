// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Mcp.Queries;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Tools;

/// <summary>Behaviour and budgets (response size, roundtrips) of retrieve_multiple.</summary>
[TestClass]
public sealed class RetrieveMultipleToolTests
{
    private const string Compact = """{"table":"account","columns":["name","revenue"]}""";

    private static IEnumerable<Entity> Accounts(int from, int count) => Enumerable.Range(from, count).Select(Fixtures.Account);

    private static async Task<string> Call(ToolDispatcher dispatcher, string json) =>
        Fixtures.Text(await dispatcher.CallAsync("retrieve_multiple", Fixtures.Args(json), CancellationToken.None));

    private static string WithCursor(string json, string cursor) => json.TrimEnd('}') + ",\"cursor\":\"" + cursor + "\"}";

    [TestMethod]
    public async Task Compact_SmallResult_IsExactAndCompact()
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(service, Fixtures.Page(Accounts(1, 2)));
        var audit = new RecordingAuditSink();

        var text = await Call(Fixtures.Dispatcher(service, audit: audit), Compact);

        Assert.AreEqual(
            "{\"table\":\"account\",\"records\":["
            + "{\"_id\":\"00000000-0000-0000-0000-000000000001\",\"name\":\"Account 001\",\"revenue\":1001},"
            + "{\"_id\":\"00000000-0000-0000-0000-000000000002\",\"name\":\"Account 002\",\"revenue\":1002}]}",
            text);
        Assert.AreEqual(
            "<fetch count=\"50\" page=\"1\"><entity name=\"account\"><attribute name=\"name\" /><attribute name=\"revenue\" /></entity></fetch>",
            queries.Single());
        var entry = audit.Entries.Single();
        Assert.AreEqual(("account", 2, 1, false), (entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    public async Task Budget_FullPageOf50_StaysWithinDefaultBudget_InOneRoundtrip()
    {
        var service = Fixtures.Service();
        Fixtures.ReturnPages(service, Fixtures.Page(Accounts(1, 50), more: true, cookie: "<cookie page=\"1\"><accountid last=\"{x}\" /></cookie>"));

        var text = await Call(Fixtures.Dispatcher(service), Compact);
        var json = JsonNode.Parse(text)!;

        Assert.AreEqual(50, json["records"]!.AsArray().Count);
        Assert.IsNull(json["truncated"]);
        Assert.IsTrue(text.Length <= 4_400, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(1, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Paging_FollowsCookieAcrossPages_OneRoundtripPerCall()
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(
            service,
            Fixtures.Page(Accounts(1, 2), more: true, cookie: "<cookie page=\"1\" />"),
            Fixtures.Page(Accounts(3, 1)));
        var dispatcher = Fixtures.Dispatcher(service);
        const string query = """{"table":"account","columns":["name"],"top":2}""";

        var first = JsonNode.Parse(await Call(dispatcher, query))!;
        var cursor = first["cursor"]!.GetValue<string>();
        var second = JsonNode.Parse(await Call(dispatcher, WithCursor(query, cursor)))!;

        Assert.AreEqual(new PagingCursor(2, "<cookie page=\"1\" />", 0, 2), PagingCursor.Decode(cursor, 50));
        Assert.AreEqual(2, first["records"]!.AsArray().Count);
        Assert.AreEqual(1, second["records"]!.AsArray().Count);
        Assert.IsNull(second["cursor"]);
        var page2 = XElement.Parse(queries[1]);
        Assert.AreEqual("2", page2.Attribute("page")!.Value);
        Assert.AreEqual("2", page2.Attribute("count")!.Value);
        Assert.AreEqual("<cookie page=\"1\" />", page2.Attribute("paging-cookie")!.Value);
        Assert.AreEqual(2, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Budget_CutsThePage_AndTheCursorContinuesWithoutGapsOrDuplicates()
    {
        const int budget = 1_000;
        var service = Fixtures.Service();
        var page = Fixtures.Page(Accounts(1, 20), more: false);
        Fixtures.ReturnPages(service, page);
        var settings = Fixtures.Settings(budget: budget);
        var audit = new RecordingAuditSink();
        var dispatcher = Fixtures.Dispatcher(service, settings, audit);
        var seen = new List<string>();
        string? cursor = null;
        var calls = 0;

        do
        {
            var text = await Call(dispatcher, cursor is null ? Compact : WithCursor(Compact, cursor));
            var json = JsonNode.Parse(text)!;
            Assert.IsTrue(text.Length <= budget, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            seen.AddRange(json["records"]!.AsArray().Select(record => record!["_id"]!.GetValue<string>()));
            cursor = json["cursor"]?.GetValue<string>();
            Assert.AreEqual(cursor is not null, json["truncated"]?.GetValue<bool>() ?? false);
            calls++;
        }
        while (cursor is not null && calls < 10);

        CollectionAssert.AreEqual(page.Entities.Select(entity => entity.Id.ToString()).ToArray(), seen.ToArray());
        Assert.IsTrue(calls > 1);
        Assert.AreEqual(calls, service.ReceivedCalls().Count());
        Assert.IsTrue(audit.Entries.All(entry => entry.Roundtrips == 1));
        Assert.IsTrue(audit.Entries.Take(calls - 1).All(entry => entry.Truncated));
    }

    [TestMethod]
    public async Task Budget_CutPageWithMoreRecords_ContinuesInSamePageThenNextPage()
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(
            service,
            Fixtures.Page(Accounts(1, 20), more: true, cookie: "<c1/>"),
            Fixtures.Page(Accounts(1, 20), more: true, cookie: "<c1/>"));
        var dispatcher = Fixtures.Dispatcher(service, Fixtures.Settings(budget: 1_000));

        var first = PagingCursor.Decode(JsonNode.Parse(await Call(dispatcher, Compact))!["cursor"]!.GetValue<string>(), 50);
        var second = JsonNode.Parse(await Call(dispatcher, WithCursor(Compact, first.Encode())))!;

        Assert.AreEqual(1, first.Page);
        Assert.IsNull(first.Cookie);
        Assert.IsTrue(first.Skip > 0);
        Assert.AreEqual(50, first.PageSize);
        Assert.AreEqual("1", XElement.Parse(queries[1]).Attribute("page")!.Value);
        Assert.AreEqual(20 - first.Skip, second["records"]!.AsArray().Count);
        Assert.AreEqual(new PagingCursor(2, "<c1/>", 0, 50), PagingCursor.Decode(second["cursor"]!.GetValue<string>(), 50));
        Assert.IsNull(second["truncated"]);
    }

    [TestMethod]
    public async Task Budget_SingleOversizedRecord_IsStillReturned()
    {
        var service = Fixtures.Service();
        var big = new Entity("account", Fixtures.Account(1).Id) { ["description"] = new string('d', 1_900) };
        Fixtures.ReturnPages(service, Fixtures.Page([big, Fixtures.Account(2)]));

        var json = JsonNode.Parse(await Call(Fixtures.Dispatcher(service, Fixtures.Settings(budget: 1_000)), """{"table":"account","columns":["description"]}"""))!;

        Assert.AreEqual(1, json["records"]!.AsArray().Count);
        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
        Assert.AreEqual(1, PagingCursor.Decode(json["cursor"]!.GetValue<string>(), 50).Skip);
    }

    [TestMethod]
    public async Task RowLimit_CapsTop()
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(service, Fixtures.Page([]));

        await Call(Fixtures.Dispatcher(service, Fixtures.Settings(rowLimit: 10)), """{"table":"account","columns":["name"],"top":500}""");

        Assert.AreEqual("10", XElement.Parse(queries.Single()).Attribute("count")!.Value);
    }

    [TestMethod]
    public async Task CursorFromLargerLimit_IsRejected()
    {
        var service = Fixtures.Service();
        var cursor = new PagingCursor(2, null, 0, 100).Encode();

        var result = await Fixtures.Dispatcher(service, Fixtures.Settings(rowLimit: 50)).CallAsync(
            "retrieve_multiple", Fixtures.Args(WithCursor(Compact, cursor)), CancellationToken.None);

        Assert.AreEqual("mcp.query.cursorInvalid", Fixtures.ErrorCode(result));
        Assert.AreEqual(0, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task FetchXml_WithTop_NeverPages()
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(service, Fixtures.Page(Accounts(1, 3), more: true, cookie: "<c/>"));

        var json = JsonNode.Parse(await Call(
            Fixtures.Dispatcher(service),
            """{"fetchXml":"<fetch top='3'><entity name='account'><attribute name='name'/></entity></fetch>"}"""))!;

        Assert.AreEqual(3, json["records"]!.AsArray().Count);
        Assert.IsNull(json["cursor"]);
        Assert.AreEqual("3", XElement.Parse(queries.Single()).Attribute("top")!.Value);
    }

    [TestMethod]
    public async Task FetchXml_LinkedColumns_AreReturnedAliased()
    {
        var service = Fixtures.Service();
        var account = Fixtures.Account(1);
        account["accountid"] = account.Id;
        account["c.fullname"] = new AliasedValue("contact", "fullname", "Linked Contact");
        account.FormattedValues["revenue"] = "$1,001.00";
        Fixtures.ReturnPages(service, Fixtures.Page([account]));
        const string fetch = "<fetch><entity name='account'><attribute name='name'/><attribute name='revenue'/><link-entity name='contact' alias='c' from='parentcustomerid' to='accountid'><attribute name='fullname'/></link-entity></entity></fetch>";

        var text = await Call(Fixtures.Dispatcher(service), "{\"fetchXml\":\"" + fetch + "\",\"formattedValues\":true}");

        Assert.AreEqual(
            "{\"table\":\"account\",\"records\":[{\"_id\":\"00000000-0000-0000-0000-000000000001\",\"name\":\"Account 001\",\"revenue\":1001,"
            + "\"c.fullname\":\"Linked Contact\",\"_formatted\":{\"revenue\":\"$1,001.00\"}}]}",
            text);
    }

    [TestMethod]
    [DataRow("""{"fetchXml":"<fetch><entity name='account'><attribute name='name'/></entity></fetch>","table":"account","columns":["name"]}""", "mcp.query.sourceAmbiguous")]
    [DataRow("""{"columns":["name"]}""", "mcp.query.sourceAmbiguous")]
    [DataRow("""{"fetchXml":"<fetch><entity name='account'><all-attributes/></entity></fetch>"}""", "mcp.query.allColumnsNotAllowed")]
    [DataRow("""{"table":"email","columns":["subject"]}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","columns":["name"],"filter":[{"column":"x_secret","value":"a"}]}""", "mcp.access.columnDenied")]
    [DataRow("""{"table":"account","columns":["name"],"cursor":"???"}""", "mcp.query.cursorInvalid")]
    public async Task Rejected_WithoutRoundtrip(string json, string code)
    {
        var service = Fixtures.Service();

        var result = await Fixtures.Dispatcher(service).CallAsync("retrieve_multiple", Fixtures.Args(json), CancellationToken.None);

        Assert.AreEqual(code, Fixtures.ErrorCode(result));
        Assert.AreEqual(0, service.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task LongTexts_MarkTheResponseTruncated_WithoutCursor()
    {
        var service = Fixtures.Service();
        var account = new Entity("account", Fixtures.Account(1).Id) { ["description"] = new string('d', 2_500) };
        Fixtures.ReturnPages(service, Fixtures.Page([account]));
        var audit = new RecordingAuditSink();

        var json = JsonNode.Parse(await Call(Fixtures.Dispatcher(service, audit: audit), """{"table":"account","columns":["description"]}"""))!;

        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
        Assert.IsNull(json["cursor"]);
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task LongTextInAnyRecord_MarksTheResponseTruncated()
    {
        var service = Fixtures.Service();
        var longText = new Entity("account", Fixtures.Account(2).Id) { ["description"] = new string('d', 2_500) };
        var shortText = new Entity("account", Fixtures.Account(1).Id) { ["description"] = "short" };
        Fixtures.ReturnPages(service, Fixtures.Page([shortText, longText]));

        var json = JsonNode.Parse(await Call(Fixtures.Dispatcher(service), """{"table":"account","columns":["description"]}"""))!;

        Assert.AreEqual(2, json["records"]!.AsArray().Count);
        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
    }

    [TestMethod]
    public async Task Budget_ReservesRoomForALongNextCursor()
    {
        const int budget = 1_000;
        var service = Fixtures.Service();
        Fixtures.ReturnPages(service, Fixtures.Page(Accounts(1, 5), more: true, cookie: "<cookie>" + new string('k', 600) + "</cookie>"));

        var text = await Call(Fixtures.Dispatcher(service, Fixtures.Settings(budget: budget)), Compact);
        var json = JsonNode.Parse(text)!;

        Assert.IsTrue(text.Length <= budget, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsTrue(json["records"]!.AsArray().Count < 5);
        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
    }

    [TestMethod]
    public void Service_IsOnlyUsedForReads()
    {
        // The reader seam exposes no write operation; this documents the contract for read tools.
        var methods = typeof(D365Tools.Mcp.Tools.IDataverseReader).GetMethods().Select(method => method.Name).ToArray();

        CollectionAssert.AreEquivalent(new[] { "get_Roundtrips", "RetrieveAsync", "RetrieveMultipleAsync", "WhoAmIAsync", "RetrieveMetadataChangesAsync", "RetrieveEntityAsync", "RetrieveOptionSetAsync", "ExecuteReadAsync" }, methods);
    }
}
