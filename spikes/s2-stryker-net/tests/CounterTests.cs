// SPDX-License-Identifier: AGPL-3.0-only

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace S2.Spike.Tests;

[TestClass]
public sealed class CounterTests
{
    [TestMethod]
    public void Steps_CountsDown() => Assert.AreEqual(3, Counter.Steps(3));
}
