// SPDX-License-Identifier: MIT

using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Acme.Plugins.Tests;

[TestClass]
public sealed class ScoreRulesTests
{
    [TestMethod]
    [DataRow(0.01, true)]
    [DataRow(10.0, true)]
    [DataRow(0.0, false)]
    [DataRow(-1.0, false)]
    [DataRow(10.01, false)]
    public void Weight_MustBeAboveZeroAndAtMostTen(double weight, bool valid)
    {
        if (valid)
        {
            ScoreRules.EnsureWeight((decimal)weight);
            return;
        }

        Assert.ThrowsExactly<D365Exception>(() => ScoreRules.EnsureWeight((decimal)weight));
    }

    [TestMethod]
    public void Score_IsCappedAndAZeroWithoutCreditLimit()
    {
        Assert.AreEqual(0m, ScoreRules.Score(null, 5m));
        Assert.AreEqual(15m, ScoreRules.Score(5000m, 3m));
        Assert.AreEqual(ScoreRules.MaximumScore, ScoreRules.Score(1_000_000m, 10m));
    }

    [TestMethod]
    [DataRow(100, "rating.high")]
    [DataRow(75, "rating.high")]
    [DataRow(74.99, "rating.medium")]
    [DataRow(40, "rating.medium")]
    [DataRow(39.99, "rating.low")]
    [DataRow(0, "rating.low")]
    public void Rating_FollowsTheThresholds(double score, string key)
    {
        Assert.AreEqual(key, ScoreRules.Rating((decimal)score).Value);
    }
}
