// SPDX-License-Identifier: AGPL-3.0-only
// Probe of language features on net462. Sections guarded by PROBE_* symbols are expected to FAIL on net462
// and are enabled one at a time (-p:DefineConstants=PROBE_xyz) to record the exact diagnostic.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace S4.Plugin;

public sealed record Point(int X, int Y);                        // positional record

public readonly record struct Pair(int A, int B);                // record struct

public sealed class Probe
{
    public required string Name { get; init; }                   // required + init

    public static string Describe(object o) => o switch          // switch expression + patterns
    {
        null => "null",
        int and > 0 => "positive",
        int => "int",
        string { Length: 0 } => "empty",
        Point(var x, _) when x > 0 => "point",
        Point or Pair => "shape",
        not null => "other",
    };

    public static int Tuples()
    {
        var (a, b) = (1, 2);                                     // ValueTuple
        return a + b;
    }

    public static void Misc(string? s, int[] arr)
    {
        using var d = new System.IO.MemoryStream();              // using declaration
        static int Local(int i) => i + 1;                        // static local function
        _ = Local(1);
        _ = s is not null;
        _ = $"{s}";
        _ = new List<int> { 1, 2 }.Select(i => i).ToList();
        _ = "abc".Contains('a');                                 // string.Contains(char) NOT in net462
    }

    public static void Names(Point p, [CallerArgumentExpression(nameof(p))] string? expr = null) { }

#if PROBE_RANGE
    public static int[] Range(int[] a) => a[1..];
#endif
#if PROBE_DIM
    public interface IDim { int Value() => 1; }
#endif
#if PROBE_SPAN
    public static int SpanUse() { Span<int> s = stackalloc int[4]; return s.Length; }
#endif
#if PROBE_STATICABSTRACT
    public interface IAdd<T> where T : IAdd<T> { static abstract T Zero { get; } }
#endif
#if PROBE_ASYNCSTREAM
    public static async System.Collections.Generic.IAsyncEnumerable<int> Gen() { yield return 1; await System.Threading.Tasks.Task.Yield(); }
#endif
#if PROBE_THROWIFNULL
    public static void Throw(object? o) => ArgumentNullException.ThrowIfNull(o);
#endif
#if PROBE_COVARIANT
    public class B { public virtual object Get() => ""; }
    public class D : B { public override string Get() => ""; }
#endif
#if PROBE_MODINIT
    [ModuleInitializer] public static void Init() { }
#endif
#if PROBE_HASHCODE
    public static int Hash() => HashCode.Combine(1, 2);
#endif
#if PROBE_DEFAULTLITERAL
    public static int DefaultLit() { int x = default; return x; }
#endif
}
