// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Environment;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Tests.TestSupport;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class ServiceEdgeTests
{
    private const string TeamSchema = """
        <entities>
          <entity name="team" primaryidfield="teamid">
            <fields>
              <field name="teamid" type="guid" primaryKey="true" />
              <field name="name" type="string" updateCompare="true" />
            </fields>
            <filter>&lt;filter&gt;&lt;condition attribute="name" operator="eq" value="Ops" /&gt;&lt;/filter&gt;</filter>
          </entity>
        </entities>
        """;

    private static ConnectionProfile Profile(EnvironmentType type) => new()
    {
        Name = "target",
        EnvironmentUrl = new Uri("https://contoso.crm4.dynamics.com/"),
        EnvironmentType = type,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode },
    };

    [TestMethod]
    public async Task Reader_FollowsThePagingCookie_AndOrdersByTheId()
    {
        var table = SchemaLoader.Parse(TeamSchema, "s").Tables[0];
        var service = Substitute.For<IOrganizationServiceAsync2>();
        var queries = new List<(int Page, string? Cookie)>();
        service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var query = (QueryExpression)call.Arg<QueryBase>();
            queries.Add((query.PageInfo.PageNumber, query.PageInfo.PagingCookie));
            Assert.AreEqual(EnvironmentReader.PageSize, query.PageInfo.Count);
            Assert.AreEqual("teamid", query.Orders.Single().AttributeName);
            Assert.AreEqual(OrderType.Ascending, query.Orders.Single().OrderType);
            CollectionAssert.AreEqual(new[] { "teamid", "name" }, query.ColumnSet.Columns.ToArray());
            Assert.AreEqual(0, query.Criteria.Conditions.Count);
            var more = query.PageInfo.PageNumber == 1;
            return new EntityCollection([new Entity("team", Guid.NewGuid())]) { MoreRecords = more, PagingCookie = more ? "cookie-1" : null };
        });

        var rows = await new EnvironmentReader(service, CancellationToken.None).RowsAsync(table);

        Assert.AreEqual(2, rows.Count);
        CollectionAssert.AreEqual(new[] { (1, (string?)null), (2, (string?)"cookie-1") }, queries);
    }

    [TestMethod]
    public async Task Reader_AppliesTheFilter_ToTheScopeOnly()
    {
        var table = SchemaLoader.Parse(TeamSchema, "s").Tables[0];
        var service = Substitute.For<IOrganizationServiceAsync2>();
        var queries = new List<QueryExpression>();
        var id = Guid.NewGuid();
        service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            queries.Add((QueryExpression)call.Arg<QueryBase>());
            return new EntityCollection([new Entity("team", id)]);
        });

        var ids = await new EnvironmentReader(service, CancellationToken.None).IdsAsync(table);

        CollectionAssert.AreEqual(new[] { id }, ids.ToArray());
        var query = queries.Single();
        CollectionAssert.AreEqual(new[] { "teamid" }, query.ColumnSet.Columns.ToArray());
        var condition = query.Criteria.Conditions.Single();
        Assert.AreEqual("name", condition.AttributeName);
        Assert.AreEqual(ConditionOperator.Equal, condition.Operator);
        CollectionAssert.AreEqual(new object[] { "Ops" }, condition.Values.ToArray());
    }

    [TestMethod]
    public async Task Diff_ReportsRecordsInTheScope_ThatTheFileLacks()
    {
        var id = Guid.Parse("40000000-0000-0000-0000-000000000005");
        var service = Substitute.For<IOrganizationServiceAsync2>();
        service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(new EntityCollection([new Entity("team", id) { ["name"] = "Ops" }]));
        using var workspace = new TestSupport.Workspace(TeamSchema, "<entities />");

        var diff = await new ConfigDataService().DiffAsync(service, workspace.Source, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "extra team 40000000-0000-0000-0000-000000000005" }, diff.Differences.Select(change => change.ToString()).ToArray());
    }

    [TestMethod]
    public void DataChange_PrintsKindTableRowAndColumns()
    {
        Assert.AreEqual("update t r (a, b)", new DataChange(DataChangeKind.Update, "t", "r", ["a", "b"]).ToString());
        Assert.AreEqual("create t r", new DataChange(DataChangeKind.Create, "t", "r", []).ToString());
        Assert.AreEqual("associate t r", new DataChange(DataChangeKind.Associate, "t", "r", []).ToString());
        Assert.AreEqual("disassociate t r", new DataChange(DataChangeKind.Disassociate, "t", "r", []).ToString());
        Assert.AreEqual("deactivate t r", new DataChange(DataChangeKind.Deactivate, "t", "r", []).ToString());
        Assert.AreEqual("delete t r", new DataChange(DataChangeKind.Delete, "t", "r", []).ToString());
        Assert.AreEqual("extra t r", new DataChange(DataChangeKind.Extra, "t", "r", []).ToString());
    }

    [TestMethod]
    public void DiffResult_HasDifferencesOnlyWithChanges()
    {
        Assert.IsFalse(new DiffResult([]).HasDifferences);
        Assert.IsTrue(new DiffResult([new DataChange(DataChangeKind.Delete, "t", "r", [])]).HasDifferences);
    }

    [TestMethod]
    [DataRow(DataOperation.Export)]
    [DataRow(DataOperation.Diff)]
    [DataRow(DataOperation.Import)]
    public void Guard_AllowsEveryOperationOnDev(DataOperation operation) =>
        DataGuard.Require(Profile(EnvironmentType.Dev), operation, allowNonDev: false);

    [TestMethod]
    [DataRow(EnvironmentType.Test)]
    [DataRow(EnvironmentType.Prod)]
    [DataRow(EnvironmentType.Build)]
    public void Guard_RefusesImportsOutsideDev_EvenWhenAllowed(EnvironmentType type)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => DataGuard.Require(Profile(type), DataOperation.Import, allowNonDev: true));

        Assert.AreEqual("configdata.guard.environmentNotAllowed", error.ErrorCode);
        Assert.AreEqual("target", error.Arg("name"));
        Assert.AreEqual(type.ToString(), error.Arg("type"));
        Assert.AreEqual("Import", error.Arg("operation"));
        Assert.IsFalse(DataGuard.IsReadOnly(DataOperation.Import));
    }

    [TestMethod]
    [DataRow(DataOperation.Export)]
    [DataRow(DataOperation.Diff)]
    public void Guard_AllowsReadsOutsideDev_OnlyWhenAllowed(DataOperation operation)
    {
        Assert.ThrowsExactly<D365Exception>(() => DataGuard.Require(Profile(EnvironmentType.Prod), operation, allowNonDev: false));

        DataGuard.Require(Profile(EnvironmentType.Prod), operation, allowNonDev: true);
        Assert.IsTrue(DataGuard.IsReadOnly(operation));
    }

    [TestMethod]
    public void Guard_NeedsAProfile() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => DataGuard.Require(null!, DataOperation.Export, allowNonDev: false));

    [TestMethod]
    public void ErrorKeys_AndEnglishTexts_AreInSync()
    {
        using var stream = typeof(ConfigDataErrorKeys).Assembly.GetManifestResourceStream("D365Tools.ConfigData.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);
        var texts = Flatten(document.RootElement, string.Empty).ToHashSet();
        var keys = typeof(ConfigDataErrorKeys).GetFields().Select(field => ((D365Tools.Runtime.I18n.TranslationKey)field.GetValue(null)!).Value).ToHashSet();

        CollectionAssert.AreEquivalent(keys.ToArray(), texts.ToArray());
    }

    private static IEnumerable<string> Flatten(JsonElement element, string prefix) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().SelectMany(property => Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name))
            : [prefix];
}
