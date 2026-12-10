// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Tools;

[TestClass]
public sealed class SearchMetadataToolTests
{
    private static async Task<(string Text, RecordingAuditSink Audit)> Call(string arguments, McpSettings? settings = null, MetadataCache? metadata = null)
    {
        var audit = new RecordingAuditSink();
        var result = await Fixtures.Dispatcher(Fixtures.Service(), settings ?? Fixtures.AllToolsets(), audit, metadata)
            .CallAsync("search_metadata", Fixtures.Args(arguments), CancellationToken.None);
        return (Fixtures.Text(result), audit);
    }

    private static JsonArray Results(string text) => JsonNode.Parse(text)!["results"]!.AsArray();

    private static MetadataCache ManyTables(int count)
    {
        var source = Substitute.For<IMetadataSource>();
        var tables = Enumerable.Range(1, count).Select(index => new TableInfo { Name = "t" + index.ToString("D3", CultureInfo.InvariantCulture), DisplayName = "Table " + index.ToString(CultureInfo.InvariantCulture) });
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(new IndexLoad(new MetadataIndex(tables, null), null));
        return new MetadataCache(source, TimeSpan.FromMinutes(1), TimeProvider.System);
    }

    [TestMethod]
    public async Task Search_MisspelledTable_FindsItFirst()
    {
        var (text, audit) = await Call("""{"query":"acount"}""");
        var results = Results(text);

        Assert.AreEqual("""{"table":"account","displayName":"Account","score":0.86}""", results[0]!.ToJsonString());
        Assert.IsTrue(results.Count <= SearchMetadataTool.DefaultTop);
        Assert.IsTrue(results.All(result => result!["score"]!.GetValue<double>() >= SearchMetadataTool.MinimumScore));
        var entry = audit.Entries.Single();
        Assert.AreEqual(("ok", (string?)null, results.Count, 0, false), (entry.Outcome, entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    public async Task Search_InOneTable_MatchesDisplayNamesOfItsColumns()
    {
        var (text, audit) = await Call("""{"query":"prio","table":"ACCOUNT"}""");
        var results = Results(text);

        Assert.AreEqual("""{"table":"account","column":"acme_priority","displayName":"Priority","type":"picklist","score":0.9}""", results.Single()!.ToJsonString());
        Assert.AreEqual("ACCOUNT", audit.Entries.Single().Table);
    }

    [TestMethod]
    public async Task Search_OrdersByScoreThenTableThenColumn()
    {
        var (text, _) = await Call("""{"query":"statecode","top":50}""");
        var results = Results(text);

        var exact = results.Where(result => result!["score"]!.GetValue<double>() == 1).Select(result => result!["table"]!.GetValue<string>()).ToArray();
        CollectionAssert.AreEqual(new[] { "account", "acme_project", "contact" }, exact);
        var scores = results.Select(result => result!["score"]!.GetValue<double>()).ToArray();
        CollectionAssert.AreEqual(scores.OrderByDescending(score => score).ToArray(), scores);
        var (owner, _) = await Call("""{"query":"a","table":"account","top":50}""");
        var names = Results(owner).Where(result => result!["score"]!.GetValue<double>() == 0.9).Select(result => result!["column"]!.GetValue<string>()).ToArray();
        CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), names);
        Assert.IsTrue(names.Length > 1);
    }

    [TestMethod]
    public async Task Search_KeepsMatchesScoringExactlyTheMinimum()
    {
        var source = Substitute.For<IMetadataSource>();
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(new IndexLoad(new MetadataIndex([new TableInfo { Name = "abxy" }, new TableInfo { Name = "axyz" }], null), null));
        using var metadata = new MetadataCache(source, TimeSpan.FromMinutes(1), TimeProvider.System);

        var (text, _) = await Call("""{"query":"abcd"}""", metadata: metadata);

        Assert.AreEqual("""{"results":[{"table":"abxy","score":0.5}]}""", text);
    }

    [TestMethod]
    public async Task Search_Top_IsCappedAtTheMaximum()
    {
        using var metadata = ManyTables(60);

        var (three, _) = await Call("""{"query":"t","top":3}""", metadata: metadata);
        var (capped, _) = await Call("""{"query":"t","top":500}""", metadata: metadata);
        var (defaulted, _) = await Call("""{"query":"t"}""", metadata: metadata);

        CollectionAssert.AreEqual(new[] { "t001", "t002", "t003" }, Results(three).Select(result => result!["table"]!.GetValue<string>()).ToArray());
        Assert.AreEqual(SearchMetadataTool.MaxTop, Results(capped).Count);
        Assert.AreEqual(SearchMetadataTool.DefaultTop, Results(defaulted).Count);
    }

    [TestMethod]
    public async Task Search_NeverReturnsBlockedTablesOrColumns()
    {
        var settings = Fixtures.AllToolsets() with { Access = new AccessPolicy([], ["contact"], ["account.name", "*priority*"]) };

        var (text, _) = await Call("""{"query":"name","top":50}""", settings);
        var (priority, _) = await Call("""{"query":"priority","top":50}""", settings);

        Assert.IsFalse(Results(text).Any(result => result!["table"]!.GetValue<string>() == "contact"));
        Assert.IsFalse(Results(text).Any(result => result!["column"]?.GetValue<string>() == "name"));
        Assert.IsTrue(Results(text).Any(result => result!["column"]?.GetValue<string>() == "acme_name"));
        Assert.IsFalse(Results(priority).Any(result => result!["column"]?.GetValue<string>().Contains("priority", StringComparison.Ordinal) == true));
        Assert.IsFalse(priority.Contains("\"score\":0.9", StringComparison.Ordinal));
        StringAssert.Contains((await Call("""{"query":"x","table":"contact"}""", settings)).Text, "mcp.access.tableDenied");
    }

    [TestMethod]
    public async Task Search_OverBudget_IsCut()
    {
        using var metadata = ManyTables(60);

        var (text, audit) = await Call("""{"query":"t","top":50}""", Fixtures.AllToolsets(1_000), metadata);

        Assert.IsTrue(text.Length <= 1_000);
        Assert.IsTrue(JsonNode.Parse(text)!["truncated"]!.GetValue<bool>());
        Assert.IsTrue(Results(text).Count < 50);
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task Search_FullFixture_FitsTheDefaultBudget()
    {
        var (text, _) = await Call("""{"query":"a","top":50}""");

        Assert.IsTrue(text.Length <= McpSettings.DefaultResponseBudget);
        Assert.IsTrue(Results(text).Count > SearchMetadataTool.DefaultTop);
        Assert.IsFalse(text.Contains("\"truncated\"", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("""{"query":"x","table":"acount"}""", "mcp.metadata.tableUnknownSuggest")]
    [DataRow("""{}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"query":"x","top":0}""", "mcp.tool.argumentInvalid")]
    public async Task Search_InvalidRequests_AreToolErrors(string arguments, string code) =>
        Assert.AreEqual(code, JsonNode.Parse((await Call(arguments)).Text)!["error"]!["code"]!.GetValue<string>());
}
