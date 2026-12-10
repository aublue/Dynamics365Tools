// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Tools;

[TestClass]
public sealed class DevToolsTests
{
    private static McpSettings Dev(int rowLimit = McpSettings.DefaultRowLimit, int budget = McpSettings.DefaultResponseBudget) =>
        Fixtures.Settings(rowLimit, budget) with { Toolsets = new HashSet<Toolset> { Toolset.Dev } };

    private static Entity Solution(int index, bool managed, string? publisher)
    {
        var solution = new Entity("solution", Guid.Parse($"00000000-0000-0000-0000-{index:D12}"))
        {
            ["uniquename"] = "acme_solution" + index,
            ["version"] = "1.0." + index + ".0",
            ["ismanaged"] = managed,
        };
        if (publisher is not null)
        {
            solution["publisher.uniquename"] = new AliasedValue("publisher", "uniquename", publisher);
        }

        return solution;
    }

    private static Entity Trace(int index, string message)
    {
        var trace = new Entity("plugintracelog", Guid.Parse($"00000000-0000-0000-0000-{index:D12}"))
        {
            ["createdon"] = new DateTime(2026, 1, 1, 0, 0, index, DateTimeKind.Utc),
            ["typename"] = "Acme.Plugins.AccountPlugin",
            ["messageblock"] = message,
            ["depth"] = 1,
        };
        trace.FormattedValues["depth"] = "one";
        return trace;
    }

    private static async Task<(string Text, List<string> Queries, RecordingAuditSink Audit)> Run(
        string tool,
        string args,
        McpSettings settings,
        params EntityCollection[] pages)
    {
        var service = Fixtures.Service();
        var queries = Fixtures.ReturnPages(service, pages);
        var audit = new RecordingAuditSink();
        var result = await Fixtures.Dispatcher(service, settings, audit).CallAsync(tool, Fixtures.Args(args), CancellationToken.None);
        return (Fixtures.Text(result), queries, audit);
    }

    [TestMethod]
    public async Task ListSolutions_ReturnsMinimalColumns_InOneRoundtrip()
    {
        var (text, queries, audit) = await Run("list_solutions", "{}", Dev(), Fixtures.Page([Solution(1, false, "acme"), Solution(2, true, null)]));

        Assert.AreEqual(
            "{\"solutions\":[{\"uniqueName\":\"acme_solution1\",\"version\":\"1.0.1.0\",\"managed\":false,\"publisher\":\"acme\"},"
            + "{\"uniqueName\":\"acme_solution2\",\"version\":\"1.0.2.0\",\"managed\":true}]}",
            text);
        Assert.AreEqual(
            "<fetch count=\"50\" page=\"1\"><entity name=\"solution\"><attribute name=\"uniquename\" /><attribute name=\"version\" /><attribute name=\"ismanaged\" />"
            + "<filter><condition attribute=\"isvisible\" operator=\"eq\" value=\"1\" /></filter><order attribute=\"uniquename\" />"
            + "<link-entity name=\"publisher\" from=\"publisherid\" to=\"publisherid\" link-type=\"outer\" alias=\"publisher\"><attribute name=\"uniquename\" /></link-entity>"
            + "</entity></fetch>",
            queries.Single());
        var entry = audit.Entries.Single();
        Assert.AreEqual(("list_solutions", "solution", 2, 1, false), (entry.Tool, entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    [DataRow("""{"name":"core","managed":true}""", "<condition attribute=\"uniquename\" operator=\"like\" value=\"%core%\" /><condition attribute=\"ismanaged\" operator=\"eq\" value=\"1\" />")]
    [DataRow("""{"managed":false}""", "<condition attribute=\"isvisible\" operator=\"eq\" value=\"1\" /><condition attribute=\"ismanaged\" operator=\"eq\" value=\"0\" /></filter>")]
    [DataRow("""{"name":"a<b"}""", "value=\"%a&lt;b%\" /></filter>")]
    public async Task ListSolutions_Filters(string args, string expected)
    {
        var (_, queries, _) = await Run("list_solutions", args, Dev(rowLimit: 5), Fixtures.Page([]));

        StringAssert.Contains(queries.Single(), expected);
        StringAssert.StartsWith(queries.Single(), "<fetch count=\"5\" page=\"1\">");
    }

    [TestMethod]
    public async Task ListSolutions_MoreRows_AreMarkedTruncated()
    {
        var (text, _, audit) = await Run("list_solutions", "{}", Dev(), Fixtures.Page([Solution(1, false, "acme")], more: true));

        StringAssert.EndsWith(text, "],\"truncated\":true}");
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task ListSolutions_IsCutToTheBudget()
    {
        var rows = Enumerable.Range(1, 40).Select(index => Solution(index, false, "publisher_with_a_long_name_" + new string('x', 20))).ToArray();

        var (text, _, audit) = await Run("list_solutions", "{}", Dev(budget: 1000), Fixtures.Page(rows));

        Assert.IsTrue(text.Length <= 1000);
        StringAssert.EndsWith(text, "],\"truncated\":true}");
        var entry = audit.Entries.Single();
        Assert.IsTrue(entry.Rows is > 1 and < 40);
        Assert.IsTrue(entry.Truncated);
    }

    [TestMethod]
    [DataRow("solution", null)]
    [DataRow("publisher", null)]
    [DataRow(null, "solution.version")]
    [DataRow(null, "publisher.uniquename")]
    public async Task ListSolutions_RespectsTheAccessPolicy(string? table, string? column)
    {
        var settings = Dev() with { Access = new AccessPolicy([], table is null ? [] : [table], column is null ? [] : [column]) };

        var (text, queries, _) = await Run("list_solutions", "{}", settings, Fixtures.Page([]));

        StringAssert.Contains(text, table is null ? "mcp.access.columnDenied" : "mcp.access.tableDenied");
        Assert.AreEqual(0, queries.Count);
    }

    [TestMethod]
    public async Task PluginTraceTail_NewestFirst_WithDefaultTop()
    {
        var (text, queries, audit) = await Run("plugin_trace_tail", "{}", Dev(), Fixtures.Page([Trace(2, "second"), Trace(1, "first")]));

        Assert.AreEqual(
            "<fetch count=\"10\" page=\"1\"><entity name=\"plugintracelog\"><attribute name=\"createdon\" /><attribute name=\"typename\" />"
            + "<attribute name=\"messagename\" /><attribute name=\"primaryentity\" /><attribute name=\"mode\" /><attribute name=\"depth\" />"
            + "<attribute name=\"correlationid\" /><attribute name=\"performanceexecutionduration\" /><attribute name=\"exceptiondetails\" />"
            + "<attribute name=\"messageblock\" /><order attribute=\"createdon\" descending=\"true\" /></entity></fetch>",
            queries.Single());
        Assert.AreEqual(
            "{\"traces\":[{\"_id\":\"00000000-0000-0000-0000-000000000002\",\"createdon\":\"2026-01-01T00:00:02Z\",\"typename\":\"Acme.Plugins.AccountPlugin\",\"depth\":1,\"messageblock\":\"second\"},"
            + "{\"_id\":\"00000000-0000-0000-0000-000000000001\",\"createdon\":\"2026-01-01T00:00:01Z\",\"typename\":\"Acme.Plugins.AccountPlugin\",\"depth\":1,\"messageblock\":\"first\"}]}",
            text);
        var entry = audit.Entries.Single();
        Assert.AreEqual(("plugintracelog", 2, 1, false), (entry.Table, entry.Rows, entry.Roundtrips, entry.Truncated));
    }

    [TestMethod]
    public async Task PluginTraceTail_Filters()
    {
        const string correlation = "00000000-0000-0000-0000-0000000000cc";

        var (_, queries, _) = await Run(
            "plugin_trace_tail",
            $$"""{"typeName":"Account","correlationId":"{{correlation}}","since":"2026-01-01T02:00:00+02:00","top":3}""",
            Dev(),
            Fixtures.Page([]));

        StringAssert.Contains(
            queries.Single(),
            "<filter><condition attribute=\"typename\" operator=\"like\" value=\"%Account%\" />"
            + "<condition attribute=\"correlationid\" operator=\"eq\" value=\"" + correlation + "\" />"
            + "<condition attribute=\"createdon\" operator=\"ge\" value=\"2026-01-01T00:00:00Z\" /></filter>");
        StringAssert.StartsWith(queries.Single(), "<fetch count=\"3\" page=\"1\">");
    }

    [TestMethod]
    public async Task PluginTraceTail_TopIsCappedByTheRowLimit()
    {
        var (_, queries, _) = await Run("plugin_trace_tail", """{"top":100}""", Dev(rowLimit: 7), Fixtures.Page([]));

        StringAssert.StartsWith(queries.Single(), "<fetch count=\"7\" page=\"1\">");
    }

    [TestMethod]
    [DataRow("""{"since":"yesterday"}""", "The argument since has")]
    [DataRow("""{"correlationId":"x"}""", "mcp.tool.argumentInvalid")]
    [DataRow("""{"top":0}""", "mcp.tool.argumentInvalid")]
    public async Task PluginTraceTail_InvalidArguments(string args, string code)
    {
        var (text, queries, _) = await Run("plugin_trace_tail", args, Dev(), Fixtures.Page([]));

        StringAssert.Contains(text, code);
        Assert.AreEqual(0, queries.Count);
    }

    [TestMethod]
    public async Task PluginTraceTail_DeniedTable_IsBlocked_DeniedColumnsAreLeftOut()
    {
        var blocked = await Run("plugin_trace_tail", "{}", Dev() with { Access = new AccessPolicy([], ["plugintracelog"], []) }, Fixtures.Page([]));
        var trimmed = await Run(
            "plugin_trace_tail", "{}", Dev() with { Access = new AccessPolicy([], [], ["plugintracelog.messageblock"]) }, Fixtures.Page([Trace(1, "secret")]));

        StringAssert.Contains(blocked.Text, "mcp.access.tableDenied");
        Assert.AreEqual(0, blocked.Queries.Count);
        Assert.IsFalse(trimmed.Queries.Single().Contains("messageblock", StringComparison.Ordinal));
        Assert.IsFalse(trimmed.Text.Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task PluginTraceTail_LongTexts_AreCutAndMarked()
    {
        var (text, _, audit) = await Run(
            "plugin_trace_tail", "{}", Dev(), Fixtures.Page([Trace(2, "short"), Trace(1, new string('x', RecordFormatter.MaxTextLength + 1))]));

        StringAssert.Contains(text, RecordFormatter.TruncationMarker);
        StringAssert.EndsWith(text, "}],\"truncated\":true}");
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task PluginTraceTail_MoreRows_AreMarkedTruncated()
    {
        var (text, _, audit) = await Run("plugin_trace_tail", "{}", Dev(), Fixtures.Page([Trace(1, "a")], more: true));

        StringAssert.EndsWith(text, "],\"truncated\":true}");
        Assert.IsTrue(audit.Entries.Single().Truncated);
    }

    [TestMethod]
    public async Task WhoAmI_IsAlsoInTheDevToolset()
    {
        var service = Fixtures.Service();
        service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(new OrganizationResponse());

        var result = await Fixtures.Dispatcher(service, Dev()).CallAsync("whoami", null, CancellationToken.None);

        Assert.IsNull(result.IsError);
        StringAssert.Contains(Fixtures.Text(result), "\"canWrite\":false");
    }

    [TestMethod]
    public void DevTools_AreNotOfferedWithTheDataToolsetOnly()
    {
        var names = Fixtures.Dispatcher(Substitute.For<IOrganizationServiceAsync2>()).ToolNames.ToList();

        CollectionAssert.DoesNotContain(names, "list_solutions");
        CollectionAssert.DoesNotContain(names, "plugin_trace_tail");
    }
}
