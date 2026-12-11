// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Solutions.Customizing;

/// <summary>The FetchXML condition operators views may use, with the number of values each takes.</summary>
public static class ViewOperators
{
    private const int Many = int.MaxValue;

    private static readonly string[] Unary =
    [
        "null", "not-null", "eq-userid", "ne-userid", "eq-userteams", "eq-useroruserteams", "eq-useroruserhierarchy",
        "eq-useroruserhierarchyandteams", "eq-businessid", "ne-businessid", "eq-userlanguage", "yesterday", "today",
        "tomorrow", "last-seven-days", "next-seven-days", "last-week", "this-week", "next-week", "last-month",
        "this-month", "next-month", "last-year", "this-year", "next-year", "last-fiscal-year", "this-fiscal-year",
        "next-fiscal-year", "last-fiscal-period", "this-fiscal-period", "next-fiscal-period",
    ];

    private static readonly string[] Single =
    [
        "eq", "ne", "neq", "gt", "ge", "lt", "le", "like", "not-like", "begins-with", "not-begin-with", "ends-with",
        "not-end-with", "on", "not-on", "on-or-before", "on-or-after", "last-x-hours", "next-x-hours", "last-x-days",
        "next-x-days", "last-x-weeks", "next-x-weeks", "last-x-months", "next-x-months", "last-x-years", "next-x-years",
        "last-x-fiscal-years", "next-x-fiscal-years", "last-x-fiscal-periods", "next-x-fiscal-periods",
        "olderthan-x-minutes", "olderthan-x-hours", "olderthan-x-days", "olderthan-x-weeks", "olderthan-x-months",
        "olderthan-x-years", "in-fiscal-year", "in-fiscal-period", "under", "eq-or-under", "not-under", "above",
        "eq-or-above",
    ];

    private static readonly string[] Pairs =
    [
        "between", "not-between", "in-fiscal-period-and-year", "in-or-before-fiscal-period-and-year",
        "in-or-after-fiscal-period-and-year",
    ];

    private static readonly string[] Lists = ["in", "not-in", "contain-values", "not-contain-values"];

    private static readonly Dictionary<string, (int Min, int Max)> Arity =
        Unary.Select(name => (name, (0, 0)))
            .Concat(Single.Select(name => (name, (1, 1))))
            .Concat(Pairs.Select(name => (name, (2, 2))))
            .Concat(Lists.Select(name => (name, (1, Many))))
            .ToDictionary(pair => pair.name, pair => pair.Item2, StringComparer.Ordinal);

    /// <summary>Gets every known operator.</summary>
    public static IEnumerable<string> Names => Arity.Keys;

    /// <summary>Returns whether an operator is known.</summary>
    /// <param name="name">The operator.</param>
    /// <returns><see langword="true"/> when it is known.</returns>
    public static bool IsKnown(string name) => Arity.ContainsKey(name);

    /// <summary>Returns whether an operator takes its values as <c>value</c> elements (lists and pairs).</summary>
    /// <param name="name">The operator.</param>
    /// <returns><see langword="true"/> for list and pair operators.</returns>
    public static bool IsList(string name) => Arity.TryGetValue(name, out var arity) && arity.Max > 1;

    /// <summary>Returns whether a known operator accepts the number of values.</summary>
    /// <param name="name">The operator.</param>
    /// <param name="count">The number of values.</param>
    /// <returns><see langword="true"/> when the count fits.</returns>
    public static bool Accepts(string name, int count) =>
        Arity.TryGetValue(name, out var arity) && count >= arity.Min && count <= arity.Max;
}
