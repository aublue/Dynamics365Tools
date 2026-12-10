// SPDX-License-Identifier: AGPL-3.0-only

using System;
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
public sealed class ListChoicesToolTests
{
    private static async Task<(string Text, RecordingAuditSink Audit)> Call(string arguments, McpSettings? settings = null, MetadataCache? metadata = null)
    {
        var audit = new RecordingAuditSink();
        var result = await Fixtures.Dispatcher(Fixtures.Service(), settings ?? Fixtures.AllToolsets(), audit, metadata)
            .CallAsync("list_choices", Fixtures.Args(arguments), CancellationToken.None);
        return (Fixtures.Text(result), audit);
    }

    private static string Code(string text) => JsonNode.Parse(text)!["error"]!["code"]!.GetValue<string>();

    /// <summary>A table whose choice columns reference a global choice without carrying its values (as live metadata may).</summary>
    private static MetadataCache GlobalOnly(int optionCount)
    {
        var table = new TableInfo
        {
            Name = "acme_task",
            Columns =
            [
                new ColumnInfo { Name = "acme_level", Type = "picklist", OptionSet = "acme_level" },
                new ColumnInfo { Name = "acme_gone", Type = "picklist", OptionSet = "acme_gone" },
                new ColumnInfo { Name = "acme_empty", Type = "status" },
            ],
        };
        var source = Substitute.For<IMetadataSource>();
        source.LoadIndexAsync(default!, default, default).ReturnsForAnyArgs(new IndexLoad(new MetadataIndex([table], null), null));
        source.LoadTableAsync(default!, default!, default).ReturnsForAnyArgs(table);
        var options = Enumerable.Range(1, optionCount).Select(value => new ChoiceOption(value, "Level " + value.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        source.LoadChoiceSetAsync(Arg.Any<IDataverseReader>(), "acme_level", Arg.Any<CancellationToken>()).Returns(new ChoiceSetInfo("acme_level", null, options));
        return new MetadataCache(source, TimeSpan.FromMinutes(1), TimeProvider.System);
    }

    [TestMethod]
    public async Task Column_LocalChoice_ReturnsValuesAndLabels()
    {
        var (text, audit) = await Call("""{"table":"account","column":"IndustryCode"}""");

        Assert.AreEqual(
            """{"table":"account","column":"industrycode","options":[{"value":1,"label":"Accounting"},{"value":2,"label":"Agriculture and Non-petrol Natural Resource Extraction"},{"value":6,"label":"Consulting"}]}""",
            text);
        var entry = audit.Entries.Single();
        Assert.AreEqual(("account", 3, false, 0), (entry.Table, entry.Rows, entry.Truncated, entry.Roundtrips));
    }

    [TestMethod]
    public async Task Column_GlobalChoice_NamesTheChoice()
    {
        var (text, _) = await Call("""{"table":"account","column":"acme_priority"}""");

        Assert.AreEqual(
            """{"table":"account","column":"acme_priority","optionSet":"acme_priority","options":[{"value":100000000,"label":"Low"},{"value":100000001,"label":"Normal"},{"value":100000002,"label":"High"}]}""",
            text);
    }

    [TestMethod]
    [DataRow("account", "statecode", 2)]
    [DataRow("account", "statuscode", 2)]
    [DataRow("acme_project", "acme_tags", 4)]
    public async Task Column_StatusAndMultiSelect_AreChoices(string table, string column, int count)
    {
        var (text, _) = await Call($$"""{"table":"{{table}}","column":"{{column}}"}""");

        Assert.AreEqual(count, JsonNode.Parse(text)!["options"]!.AsArray().Count);
    }

    [TestMethod]
    public async Task OptionSetWithTable_NamesTheArgument()
    {
        var (text, _) = await Call("""{"optionSet":"acme_priority","table":"account"}""");

        Assert.AreEqual("The argument optionSet has an invalid type or value. (mcp.tool.argumentInvalid)", JsonNode.Parse(text)!["error"]!["message"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task OptionSet_ReturnsTheGlobalChoice()
    {
        var (text, audit) = await Call("""{"optionSet":"acme_projecttag"}""");

        StringAssert.StartsWith(text, """{"optionSet":"acme_projecttag","displayName":"Project Tag","options":[{"value":100000000,"label":"Internal"},""");
        Assert.AreEqual(4, JsonNode.Parse(text)!["options"]!.AsArray().Count);
        Assert.IsNull(audit.Entries.Single().Table);
    }

    [TestMethod]
    public async Task Column_ValuesOnlyInTheGlobalChoice_AreLoadedFromIt()
    {
        using var metadata = GlobalOnly(2);

        var (level, _) = await Call("""{"table":"acme_task","column":"acme_level"}""", metadata: metadata);
        var (gone, _) = await Call("""{"table":"acme_task","column":"acme_gone"}""", metadata: metadata);
        var (empty, _) = await Call("""{"table":"acme_task","column":"acme_empty"}""", metadata: metadata);
        var (byName, _) = await Call("""{"optionSet":"acme_level"}""", metadata: metadata);

        Assert.AreEqual("""{"table":"acme_task","column":"acme_level","optionSet":"acme_level","options":[{"value":1,"label":"Level 1"},{"value":2,"label":"Level 2"}]}""", level);
        Assert.AreEqual("mcp.metadata.choiceSetUnknown", Code(gone));
        Assert.AreEqual("""{"table":"acme_task","column":"acme_empty","options":[]}""", empty);
        Assert.AreEqual("""{"optionSet":"acme_level","options":[{"value":1,"label":"Level 1"},{"value":2,"label":"Level 2"}]}""", byName);
    }

    [TestMethod]
    public async Task OverBudget_IsCut()
    {
        using var metadata = GlobalOnly(500);

        var (text, audit) = await Call("""{"table":"acme_task","column":"acme_level"}""", Fixtures.AllToolsets(1_000), metadata);

        Assert.IsTrue(text.Length <= 1_000);
        var json = JsonNode.Parse(text)!;
        Assert.IsTrue(json["truncated"]!.GetValue<bool>());
        Assert.AreEqual(audit.Entries.Single().Rows, json["options"]!.AsArray().Count);
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    [DataRow("""{"table":"account","column":"name"}""", "mcp.metadata.notChoice")]
    [DataRow("""{"table":"account","column":"industrycod"}""", "mcp.metadata.columnUnknownSuggest")]
    [DataRow("""{"table":"account"}""", "mcp.tool.argumentMissing")]
    [DataRow("""{}""", "mcp.tool.argumentMissing")]
    [DataRow("""{"optionSet":"acme_priority","table":"account"}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"optionSet":"missing"}""", "mcp.metadata.choiceSetUnknown")]
    [DataRow("""{"table":"email","column":"subject"}""", "mcp.access.tableDenied")]
    [DataRow("""{"table":"account","column":"acme_secret"}""", "mcp.access.columnDenied")]
    public async Task InvalidRequests_AreToolErrors(string arguments, string code) =>
        Assert.AreEqual(code, Code((await Call(arguments)).Text));

    [TestMethod]
    public async Task NotAChoice_NamesTableAndColumn()
    {
        var (text, _) = await Call("""{"table":"account","column":"NAME"}""", Fixtures.AllToolsets() with { Access = AccessPolicy.Default });

        Assert.AreEqual("The column name of table account is not a choice column. (mcp.metadata.notChoice)", JsonNode.Parse(text)!["error"]!["message"]!.GetValue<string>());
    }
}
