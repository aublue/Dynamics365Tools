// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Validation.Tests;

/// <summary>The committed rules bundles, embedded in the test assembly as a plug-in embeds its bundle.</summary>
internal static class Bundles
{
    public const string Vector = "vector-rules.js";

    public const string Account = "account-rules.js";

    public static ValidationScript Load(string name) => ValidationScript.FromEmbeddedResource(typeof(Bundles).Assembly, name);
}

internal static class Errors
{
    /// <summary>Runs the action and returns the keyed exception it throws.</summary>
    public static D365Exception Capture(Action action)
    {
        return Assert.ThrowsExactly<D365Exception>(action);
    }

    /// <summary>Returns the value of a placeholder argument of an error.</summary>
    public static object? Argument(D365Exception exception, string name)
    {
        Assert.IsTrue(exception.Error.Arguments.TryGetValue(name, out var value), "argument " + name);
        return value;
    }
}
