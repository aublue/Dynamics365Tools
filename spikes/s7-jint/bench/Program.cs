// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using S7.JintHost;

const string Json = "{\"name\":\"ACME\",\"email\":\"a@b.de\",\"balance\":10,\"iban\":\"DE89370400440532013000\"}";
var src = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "validation.js"));

var sw = Stopwatch.StartNew();
if (args.Length > 0 && args[0] == "split")
{
    _ = new Acornima.Parser().ParseScript("var a = 1;");
    Console.WriteLine($"Acornima parse: {sw.Elapsed.TotalMilliseconds:F1} ms");
    _ = Jint.Engine.PrepareScript("var a = 1;");
    Console.WriteLine($"trivial PrepareScript (parser JIT/static init): {sw.Elapsed.TotalMilliseconds:F1} ms");
    sw.Restart();
}

var validator = new ScriptValidator(src);
var parseMs = sw.Elapsed.TotalMilliseconds;
var engine = validator.CreateEngine();
var engineMs = sw.Elapsed.TotalMilliseconds - parseMs;
ScriptValidator.Call(engine, "validateAccount", Json);
var totalMs = sw.Elapsed.TotalMilliseconds;
Console.WriteLine($"cold (fresh process, JIT incl.): prepare {parseMs:F1} ms, engine+execute {engineMs:F1} ms, first call {totalMs - parseMs - engineMs:F1} ms, total {totalMs:F1} ms");

var times = new double[500];
for (var i = 0; i < times.Length; i++)
{
    sw.Restart();
    validator.Call("validateAccount", Json);
    times[i] = sw.Elapsed.TotalMilliseconds;
}

Array.Sort(times);
Console.WriteLine($"new engine per call: median {times[250]:F2} p95 {times[475]:F2} max {times[499]:F2} ms");
for (var i = 0; i < times.Length; i++)
{
    sw.Restart();
    ScriptValidator.Call(engine, "validateAccount", Json);
    times[i] = sw.Elapsed.TotalMilliseconds;
}

Array.Sort(times);
Console.WriteLine($"reused engine: median {times[250]:F3} p95 {times[475]:F3} max {times[499]:F3} ms");
