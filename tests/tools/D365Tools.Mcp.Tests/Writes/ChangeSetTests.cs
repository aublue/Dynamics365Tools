// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Tests.Writes;

[TestClass]
public sealed class ChangeSetTests
{
    private static readonly TableInfo Table = new()
    {
        Name = "acme_item",
        Columns =
        [
            new ColumnInfo { Name = "acme_name", Type = "string" },
            new ColumnInfo { Name = "acme_locked", Type = "string", ReadOnly = true },
            new ColumnInfo { Name = "acme_code", Type = "string", NoUpdate = true },
            new ColumnInfo { Name = "acme_state", Type = "integer", NoCreate = true },
        ],
    };

    private static readonly QueryValidator Validator = new(new MetadataIndex([Table], null), AccessPolicy.Default);

    private static ChangeSet Build(string json, bool update) =>
        ChangeSet.Build(Table, Validator, JsonElement.Parse(json), AccessPolicy.Default, update);

    private static D365Error Fails(string json, bool update) =>
        Assert.ThrowsExactly<D365Exception>(() => Build(json, update)).Error;

    [TestMethod]
    public void Build_NormalizesNames_AndKeepsTheGivenValuesForThePreview()
    {
        var changes = Build("""{"ACME_NAME":"x","acme_code":"c"}""", update: false);

        CollectionAssert.AreEqual(new[] { "acme_code", "acme_name" }, changes.Columns.ToArray());
        Assert.AreEqual("{\"acme_name\":\"x\",\"acme_code\":\"c\"}", changes.Preview.ToJsonString());
        var entity = changes.Apply(new Entity("acme_item"));
        Assert.AreEqual(("x", "c"), ((string)entity["acme_name"], (string)entity["acme_code"]));
    }

    [TestMethod]
    public void Build_ReadOnlyColumns_DependOnTheOperation()
    {
        Assert.AreEqual(1, Build("""{"acme_state":1}""", update: true).Columns.Count);
        Assert.AreEqual(1, Build("""{"acme_code":"c"}""", update: false).Columns.Count);

        var create = Fails("""{"acme_state":1}""", update: false);
        var update = Fails("""{"acme_code":"c"}""", update: true);
        var never = Fails("""{"acme_locked":"x"}""", update: false);

        Assert.AreEqual("mcp.write.columnReadOnly", create.ErrorCode);
        Assert.IsTrue(create.Arguments.TryGetValue("operation", out var createOperation));
        Assert.AreEqual("create", createOperation);
        Assert.IsTrue(update.Arguments.TryGetValue("operation", out var updateOperation));
        Assert.AreEqual("update", updateOperation);
        Assert.IsTrue(update.Arguments.TryGetValue("table", out var table));
        Assert.AreEqual("acme_item", table);
        Assert.IsTrue(update.Arguments.TryGetValue("column", out var column));
        Assert.AreEqual("acme_code", column);
        Assert.AreEqual("mcp.write.columnReadOnly", never.ErrorCode);
        Assert.AreEqual("mcp.write.columnReadOnly", Fails("""{"acme_locked":"x"}""", update: true).ErrorCode);
    }

    [TestMethod]
    public void Build_ChecksThePolicyBeforeTheMetadata()
    {
        var access = new AccessPolicy([], [], ["acme_item.acme_secretthing"]);

        var error = Assert.ThrowsExactly<D365Exception>(() =>
            ChangeSet.Build(Table, Validator, JsonElement.Parse("""{"acme_secretthing":1}"""), access, update: false)).Error;

        Assert.AreEqual("mcp.access.columnDenied", error.ErrorCode);
    }

    [TestMethod]
    public void Build_Empty_IsMissing()
    {
        var error = Fails("{}", update: false);

        Assert.AreEqual("mcp.tool.argumentMissing", error.ErrorCode);
        Assert.IsTrue(error.Arguments.TryGetValue("argument", out var argument));
        Assert.AreEqual("values", argument);
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        var values = JsonElement.Parse("{}");

        Assert.ThrowsExactly<ArgumentNullException>(() => ChangeSet.Build(null!, Validator, values, AccessPolicy.Default, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChangeSet.Build(Table, null!, values, AccessPolicy.Default, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChangeSet.Build(Table, Validator, values, null!, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => Build("""{"acme_name":"x"}""", false).Apply(null!));
    }
}
