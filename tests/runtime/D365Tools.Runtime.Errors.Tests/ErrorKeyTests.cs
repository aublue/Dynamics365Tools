// SPDX-License-Identifier: MIT

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Errors.Tests;

[TestClass]
public sealed class ErrorKeyTests
{
    [TestMethod]
    public void ToString_ReturnsKeyValue()
    {
        var key = new ErrorKey("validation.required");

        Assert.AreEqual("validation.required", key.ToString());
    }

    [TestMethod]
    public void Equality_IsValueBased()
    {
        Assert.AreEqual(new ErrorKey("a.b"), new ErrorKey("a.b"));
        Assert.AreNotEqual(new ErrorKey("a.b"), new ErrorKey("a.c"));
    }
}
