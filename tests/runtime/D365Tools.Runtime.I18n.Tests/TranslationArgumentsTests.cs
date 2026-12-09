// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.I18n.Tests;

[TestClass]
public sealed class TranslationArgumentsTests
{
    [TestMethod]
    [DataRow("a")]
    [DataRow("z")]
    [DataRow("A")]
    [DataRow("Z")]
    [DataRow("0")]
    [DataRow("9")]
    [DataRow("_")]
    [DataRow("field_Name2")]
    public void Argument_ValidName_KeepsNameAndValue(string name)
    {
        var argument = new TranslationArgument(name, 5);

        Assert.AreEqual(name, argument.Name);
        Assert.AreEqual(5, argument.Value);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a-b")]
    [DataRow("a.b")]
    [DataRow("ä")]
    [DataRow("`")]
    [DataRow("{")]
    [DataRow("@")]
    [DataRow("[")]
    [DataRow("/")]
    [DataRow(":")]
    public void Argument_InvalidName_ThrowsArgument(string? name)
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => new TranslationArgument(name!, 1));

        Assert.AreEqual("name", exception.ParamName);
        Assert.StartsWith(
            "A placeholder name consists of ASCII letters, digits and underscores.",
            exception.Message,
            StringComparison.Ordinal);
    }

    [TestMethod]
    public void Argument_NullValue_IsAllowed()
    {
        Assert.IsNull(new TranslationArgument("a", null).Value);
    }

    [TestMethod]
    public void Empty_HasNoItems()
    {
        Assert.IsEmpty(TranslationArguments.Empty);
        Assert.AreSame(TranslationArguments.Empty, TranslationArguments.Create());
    }

    [TestMethod]
    public void Create_KeepsOrderAndValues()
    {
        var arguments = TranslationArguments.Create(new TranslationArgument("b", 2), new TranslationArgument("a", "x"));

        Assert.HasCount(2, arguments);
        Assert.AreEqual("b", arguments[0].Name);
        Assert.AreEqual("a", arguments[1].Name);
        CollectionAssert.AreEqual(new object[] { 2, "x" }, arguments.Select(argument => argument.Value).ToArray());
    }

    [TestMethod]
    public void Create_CopiesTheArray()
    {
        var source = new[] { new TranslationArgument("a", 1) };
        var arguments = TranslationArguments.Create(source);

        source[0] = new TranslationArgument("b", 2);

        Assert.AreEqual("a", arguments[0].Name);
    }

    [TestMethod]
    public void Create_Null_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => TranslationArguments.Create(null!));

        Assert.AreEqual("arguments", exception.ParamName);
    }

    [TestMethod]
    public void Create_DuplicateName_ThrowsArgument()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(
            () => TranslationArguments.Create(new TranslationArgument("a", 1), new TranslationArgument("a", 2)));

        Assert.AreEqual("arguments", exception.ParamName);
        Assert.StartsWith("Placeholder names must be set and unique.", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Create_DefaultArgument_ThrowsArgument()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => TranslationArguments.Create(default(TranslationArgument)));

        Assert.AreEqual("arguments", exception.ParamName);
    }

    [TestMethod]
    public void Create_NamesDifferingInCase_AreDistinct()
    {
        var arguments = TranslationArguments.Create(new TranslationArgument("a", 1), new TranslationArgument("A", 2));

        Assert.HasCount(2, arguments);
    }

    [TestMethod]
    public void With_ReturnsNewSetAndKeepsOriginal()
    {
        var original = TranslationArguments.Empty.With("a", 1);

        var extended = original.With("b", 2);

        Assert.HasCount(1, original);
        Assert.HasCount(2, extended);
        Assert.AreEqual("a", extended[0].Name);
        Assert.AreEqual("b", extended[1].Name);
        Assert.AreEqual(2, extended[1].Value);
    }

    [TestMethod]
    public void With_DuplicateName_ThrowsArgument()
    {
        var arguments = TranslationArguments.Empty.With("a", 1);

        Assert.ThrowsExactly<ArgumentException>(() => arguments.With("a", 2));
    }

    [TestMethod]
    public void With_InvalidName_ThrowsArgument()
    {
        Assert.ThrowsExactly<ArgumentException>(() => TranslationArguments.Empty.With("a b", 2));
    }

    [TestMethod]
    public void TryGetValue_FindsMatchingName()
    {
        var arguments = TranslationArguments.Empty.With("a", 1).With("b", null).With("c", 3);

        Assert.IsTrue(arguments.TryGetValue("c", out var third));
        Assert.AreEqual(3, third);
        Assert.IsTrue(arguments.TryGetValue("b", out var second));
        Assert.IsNull(second);
    }

    [TestMethod]
    public void TryGetValue_UnknownOrDifferentCase_ReturnsFalse()
    {
        var arguments = TranslationArguments.Empty.With("name", 1);

        Assert.IsFalse(arguments.TryGetValue("Name", out var value));
        Assert.IsNull(value);
        Assert.IsFalse(TranslationArguments.Empty.TryGetValue("name", out _));
    }

    [TestMethod]
    public void Enumerators_YieldItemsInOrder()
    {
        var arguments = TranslationArguments.Empty.With("a", 1).With("b", 2);

        var generic = new List<string>();
        foreach (var argument in arguments)
        {
            generic.Add(argument.Name);
        }

        var nonGeneric = new List<string>();
        foreach (TranslationArgument argument in (IEnumerable)arguments)
        {
            nonGeneric.Add(argument.Name);
        }

        Assert.AreEqual("a,b", string.Join(",", generic));
        Assert.AreEqual("a,b", string.Join(",", nonGeneric));
    }
}
