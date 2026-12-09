// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Jint.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace S7.JintHost.Tests;

[TestClass]
public sealed class ValidationTests
{
    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "js", name));

    private static readonly ScriptValidator Validation = new(Read("validation.js"));

    private static string Run(string fn, string json) => Validation.Call(fn, json);

    [TestMethod]
    public void ValidIbanPasses()
    {
        Assert.AreEqual("{\"valid\":true,\"errors\":[]}", Run("validateIban", "\"DE89 3704 0044 0532 0130 00\""));
    }

    [TestMethod]
    public void BadChecksumReturnsKey()
    {
        using var doc = JsonDocument.Parse(Run("validateIban", "\"DE89370400440532013001\""));
        Assert.IsFalse(doc.RootElement.GetProperty("valid").GetBoolean());
        Assert.AreEqual("validation.iban.checksum", doc.RootElement.GetProperty("errors")[0].GetProperty("key").GetString());
    }

    [TestMethod]
    public void AccountCollectsErrorsWithParams()
    {
        using var doc = JsonDocument.Parse(Run("validateAccount", "{\"name\":\"\",\"email\":\"x\",\"balance\":-1,\"iban\":\"DE00\"}"));
        var errors = doc.RootElement.GetProperty("errors");
        Assert.AreEqual(4, errors.GetArrayLength());
        Assert.AreEqual("name", errors[0].GetProperty("params").GetProperty("field").GetString());
    }

    private static ScriptValidator Hostile(Action<EngineLimits>? tune = null)
    {
        var limits = new EngineLimits();
        tune?.Invoke(limits);
        return new ScriptValidator(Read("hostile.js"), limits);
    }

    [TestMethod]
    public void TimeoutTriggers()
    {
        var v = Hostile(l => { l.Timeout = TimeSpan.FromMilliseconds(300); l.MaxStatements = int.MaxValue; });
        var sw = Stopwatch.StartNew();
        Assert.ThrowsExactly<TimeoutException>(() => v.Call("spinForever", "null"));
        Assert.IsLessThan(2000, sw.ElapsedMilliseconds);
    }

    [TestMethod]
    public void DefaultTimeoutIsTwoSeconds()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(2), new EngineLimits().Timeout);
    }

    [TestMethod]
    public void StatementLimitTriggers()
    {
        var v = Hostile();
        Assert.ThrowsExactly<StatementsCountOverflowException>(() => v.Call("manyStatements", "null"));
    }

    [TestMethod]
    public void RecursionLimitTriggers()
    {
        var v = Hostile();
        Assert.ThrowsExactly<RecursionDepthOverflowException>(() => v.Call("recurse", "null"));
    }

    [TestMethod]
    public void RecursionWithinLimitWorks()
    {
        var v = Hostile();
        var engine = v.CreateEngine();
        Assert.IsNotNull(engine.Evaluate("recurse(30)"));
    }

    [TestMethod]
    public void MemoryLimitTriggers()
    {
        var v = Hostile(l => { l.MaxStatements = int.MaxValue; l.Timeout = TimeSpan.FromSeconds(30); });
        Assert.ThrowsExactly<MemoryLimitExceededException>(() => v.Call("allocate", "null"));
    }

    [TestMethod]
    public void RegexTimeoutTriggers()
    {
        var v = Hostile(l => l.RegexTimeout = TimeSpan.FromMilliseconds(100));
        var ex = Assert.Throws<Exception>(() => v.Call("regexBomb", "null"));
        Console.WriteLine("regex failure type: " + ex.GetType().FullName);
    }

    [TestMethod]
    public void BenchmarkColdAndWarm()
    {
        var src = Read("validation.js");
        const string json = "{\"name\":\"ACME\",\"email\":\"a@b.de\",\"balance\":10,\"iban\":\"DE89370400440532013000\"}";

        var sw = Stopwatch.StartNew();
        var cold = new ScriptValidator(src);
        var first = cold.Call("validateAccount", json);
        var firstMs = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"process-cold (JIT included): parse+engine+first call = {firstMs:F1} ms");

        // Steady-state "cold" as in a plugin execution: prepared script exists, new engine per call.
        var times = new double[200];
        for (var i = 0; i < times.Length; i++)
        {
            sw.Restart();
            cold.Call("validateAccount", json);
            times[i] = sw.Elapsed.TotalMilliseconds;
        }

        Array.Sort(times);
        Console.WriteLine($"new engine per call: median {times[100]:F2} ms, p95 {times[190]:F2} ms, max {times[199]:F2} ms");

        var engine = cold.CreateEngine();
        for (var i = 0; i < times.Length; i++)
        {
            sw.Restart();
            ScriptValidator.Call(engine, "validateAccount", json);
            times[i] = sw.Elapsed.TotalMilliseconds;
        }

        Array.Sort(times);
        Console.WriteLine($"reused engine warm: median {times[100]:F3} ms, p95 {times[190]:F3} ms, max {times[199]:F3} ms");

        Assert.IsLessThan(500, firstMs);
        Assert.IsLessThan(20, times[190]);
        Assert.IsTrue(first.Contains("\"valid\":true", StringComparison.Ordinal));
    }
}
