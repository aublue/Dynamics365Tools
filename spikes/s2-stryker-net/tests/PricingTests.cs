// SPDX-License-Identifier: AGPL-3.0-only

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace S2.Spike.Tests;

[TestClass]
public sealed class PricingTests
{
    private static Pricing Create() => new(Substitute.For<ITracer>());

    [TestMethod]
    public void Total_BelowThreshold_NoDiscount() => Assert.AreEqual(18m, Create().Total(9, 2m));

    [TestMethod]
    public void Total_AtThreshold_Discounted() => Assert.AreEqual(18m, Create().Total(10, 2m));

    [TestMethod]
    public void ClampToMax_Above_ReturnsMax() => Assert.AreEqual(5, Create().ClampToMax(9, 5));

    [TestMethod]
    public void ClampToMax_Below_ReturnsValue() => Assert.AreEqual(3, Create().ClampToMax(3, 5));
}
