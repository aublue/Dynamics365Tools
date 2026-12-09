// SPDX-License-Identifier: MIT

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Errors.Tests;

[TestClass]
public sealed class GuardTests
{
    [TestMethod]
    public void NotNull_ReturnsSameInstance()
    {
        var value = new object();

        Assert.AreSame(value, Guard.NotNull(value));
    }

    [TestMethod]
    public void NotNull_Null_ThrowsWithArgumentExpression()
    {
        string? input = null;

        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => Guard.NotNull(input));

        Assert.AreEqual("input", exception.ParamName);
    }

    [TestMethod]
    public void NotNullOrEmpty_ReturnsValue()
    {
        Assert.AreEqual("a", Guard.NotNullOrEmpty("a"));
    }

    [TestMethod]
    public void NotNullOrEmpty_Null_ThrowsArgumentNull()
    {
        string? input = null;

        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => Guard.NotNullOrEmpty(input));

        Assert.AreEqual("input", exception.ParamName);
    }

    [TestMethod]
    public void NotNullOrEmpty_Empty_ThrowsArgumentWithMessage()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => Guard.NotNullOrEmpty(string.Empty, "name"));

        Assert.AreEqual("name", exception.ParamName);
        Assert.StartsWith("The value cannot be empty.", exception.Message, StringComparison.Ordinal);
    }
}
