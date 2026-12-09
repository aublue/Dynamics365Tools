// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Tools;

[TestClass]
public sealed class ToolArgumentsTests
{
    private static ToolArguments Of(string json) => new(Fixtures.Args(json));

    private static string ErrorOf(Action action) => Assert.ThrowsExactly<D365Exception>(action).ErrorCode;

    [TestMethod]
    public void NullArguments_BehaveLikeEmpty()
    {
        var arguments = new ToolArguments(null);

        Assert.IsFalse(arguments.Has("table"));
        Assert.IsNull(arguments.OptionalString("table"));
        Assert.IsFalse(arguments.Flag("formattedValues"));
        Assert.IsNull(arguments.OptionalPositiveInt("top"));
        Assert.AreEqual(0, arguments.OptionalObjects("filter").Count);
    }

    [TestMethod]
    public void JsonNull_CountsAsAbsent()
    {
        var arguments = Of("""{"table":null}""");

        Assert.IsFalse(arguments.Has("table"));
        Assert.AreEqual("mcp.tool.argumentMissing", ErrorOf(() => arguments.RequiredString("table")));
    }

    [TestMethod]
    public void Strings_AreTrimmed_AndBlankIsInvalid()
    {
        Assert.AreEqual("account", Of("""{"table":" account "}""").RequiredString("table"));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"table":"  "}""").OptionalString("table")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"table":5}""").OptionalString("table")));
    }

    [TestMethod]
    public void RequiredGuid_ParsesOrThrows()
    {
        Assert.AreEqual(Guid.Parse("4a6e0d4c-1111-4222-8333-944455556666"), Of("""{"id":"4a6e0d4c-1111-4222-8333-944455556666"}""").RequiredGuid("id"));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"id":"x"}""").RequiredGuid("id")));
        Assert.AreEqual("mcp.tool.argumentMissing", ErrorOf(() => Of("{}").RequiredGuid("id")));
    }

    [TestMethod]
    public void Flag_AcceptsBooleansOnly()
    {
        Assert.IsTrue(Of("""{"f":true}""").Flag("f"));
        Assert.IsFalse(Of("""{"f":false}""").Flag("f"));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"f":"true"}""").Flag("f")));
    }

    [TestMethod]
    public void OptionalPositiveInt_Validates()
    {
        Assert.AreEqual(1, Of("""{"top":1}""").OptionalPositiveInt("top"));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"top":0}""").OptionalPositiveInt("top")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"top":1.5}""").OptionalPositiveInt("top")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"top":"5"}""").OptionalPositiveInt("top")));
    }

    [TestMethod]
    public void RequiredStrings_Validates()
    {
        CollectionAssert.AreEqual(new[] { "a", "b" }, Of("""{"c":["a"," b"]}""").RequiredStrings("c") as System.Collections.ICollection);
        Assert.AreEqual("mcp.tool.argumentMissing", ErrorOf(() => Of("""{"c":[]}""").RequiredStrings("c")));
        Assert.AreEqual("mcp.tool.argumentMissing", ErrorOf(() => Of("{}").RequiredStrings("c")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"c":"a"}""").RequiredStrings("c")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"c":["a",1]}""").RequiredStrings("c")));
    }

    [TestMethod]
    public void OptionalObjects_RequireObjects()
    {
        Assert.AreEqual(2, Of("""{"o":[{},{"a":1}]}""").OptionalObjects("o").Count);
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"o":[1]}""").OptionalObjects("o")));
        Assert.AreEqual("mcp.tool.argumentInvalid", ErrorOf(() => Of("""{"o":{}}""").OptionalObjects("o")));
    }

    [TestMethod]
    public void Errors_NameTheArgument()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => Of("{}").RequiredString("table"));

        Assert.IsTrue(exception.Error.Arguments.TryGetValue("argument", out var name));
        Assert.AreEqual("table", name);
        Assert.IsTrue(ToolArguments.Invalid("x").Error.Arguments.TryGetValue("argument", out var invalid));
        Assert.AreEqual("x", invalid);
    }
}
