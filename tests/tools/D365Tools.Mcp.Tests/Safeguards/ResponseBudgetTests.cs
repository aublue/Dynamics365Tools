// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Safeguards;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Safeguards;

[TestClass]
public sealed class ResponseBudgetTests
{
    // Each record is {"v":"xxxxx"} = 13 characters.
    private static readonly JsonNode[] Records =
    [
        new JsonObject { ["v"] = "aaaaa" },
        new JsonObject { ["v"] = "bbbbb" },
        new JsonObject { ["v"] = "ccccc" },
    ];

    [TestMethod]
    [DataRow(100, 0, 3)]
    [DataRow(41, 0, 3)]
    [DataRow(40, 0, 2)]
    [DataRow(27, 0, 2)]
    [DataRow(26, 0, 1)]
    [DataRow(13, 0, 1)]
    [DataRow(30, 3, 2)]
    [DataRow(30, 4, 1)]
    [DataRow(1, 50, 1)]
    public void Fit_TakesRecordsWhileTheyFit_AtLeastOne(int budget, int envelope, int expected)
    {
        Assert.AreEqual(expected, new ResponseBudget(budget).Fit(Records, envelope));
    }

    [TestMethod]
    [DataRow(99, true)]
    [DataRow(100, true)]
    [DataRow(101, false)]
    public void Allows_IsInclusive(int length, bool expected)
    {
        Assert.AreEqual(expected, new ResponseBudget(100).Allows(length));
    }

    [TestMethod]
    public void Fit_NoRecords_ReturnsZero()
    {
        Assert.AreEqual(0, new ResponseBudget(10).Fit([], 100));
    }

    [TestMethod]
    public void Constructor_Validates()
    {
        Assert.AreEqual(5, new ResponseBudget(5).Characters);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ResponseBudget(0));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ResponseBudget(1).Fit(null!, 0));
    }
}
