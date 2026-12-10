// SPDX-License-Identifier: MIT

using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Validation.Tests;

/// <summary>
/// Measures the account rules through Jint and checks the warm budget (20 ms per validation). The cold value here is
/// "first validation of a fresh script" in a test process where other tests may already have loaded Jint; the true
/// first call in a process was measured in the spike and must be measured again in the sandbox (ADR 0042).
/// </summary>
[TestClass]
public sealed class PerformanceTests
{
    private const int WarmRuns = 200;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Performance")]
    public void AccountRules_StayWithinTheWarmBudget()
    {
        var account = new Account { Name = "Contoso", AccountNumber = "DE-1234", Revenue = new Money(2_000_000m), NumberOfEmployees = 12 };
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        var cold = Stopwatch.StartNew();
        validator.Validate(account);
        cold.Stop();
        var warm = Enumerable.Range(0, WarmRuns).Select(_ =>
        {
            var watch = Stopwatch.StartNew();
            validator.Validate(account);
            return watch.Elapsed.TotalMilliseconds;
        }).Order().ToList();

        var median = warm[WarmRuns / 2];
        TestContext.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"cold {cold.Elapsed.TotalMilliseconds:F1} ms, warm median {median:F3} ms, p95 {warm[WarmRuns * 95 / 100]:F3} ms, max {warm[^1]:F3} ms"));
        Assert.IsLessThan(20d, median);
        Assert.IsLessThan(5000d, cold.Elapsed.TotalMilliseconds);
    }
}
