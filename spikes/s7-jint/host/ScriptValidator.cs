// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Acornima.Ast;
using Jint;

namespace S7.JintHost;

/// <summary>Limits applied to every engine.</summary>
public sealed class EngineLimits
{
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);

    public int MaxStatements { get; set; } = 1_000_000;

    public int MaxRecursionDepth { get; set; } = 64;

    public long MaxMemoryBytes { get; set; } = 32L * 1024 * 1024;

    public TimeSpan RegexTimeout { get; set; } = TimeSpan.FromMilliseconds(250);
}

/// <summary>
/// Parses a script once and runs it in a fresh, constrained engine per call
/// (the prepared script is immutable and thread-safe, engines are not).
/// </summary>
public sealed class ScriptValidator
{
    private readonly Prepared<Script> _script;
    private readonly EngineLimits _limits;

    public ScriptValidator(string source, EngineLimits? limits = null)
    {
        _limits = limits ?? new EngineLimits();
        _script = Engine.PrepareScript(source);
    }

    public Engine CreateEngine()
    {
        var engine = new Engine(options => options
            .TimeoutInterval(_limits.Timeout)
            .MaxStatements(_limits.MaxStatements)
            .LimitRecursion(_limits.MaxRecursionDepth)
            .LimitMemory(_limits.MaxMemoryBytes)
            .RegexTimeoutInterval(_limits.RegexTimeout));
        engine.Execute(_script);
        return engine;
    }

    /// <summary>JSON in, JSON out, on a fresh engine.</summary>
    public string Call(string functionName, string json) => Call(CreateEngine(), functionName, json);

    /// <summary>JSON in, JSON out, on a caller-supplied (possibly reused) engine.</summary>
    public static string Call(Engine engine, string functionName, string json)
    {
        return engine.Invoke("__invoke", functionName, json).AsString();
    }
}
