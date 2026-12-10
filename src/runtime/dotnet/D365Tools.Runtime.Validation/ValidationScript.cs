// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Acornima.Ast;
using D365Tools.Runtime.Errors;
using Jint;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// The rules bundle (<c>validation-rules.js</c>), parsed once on first use. Immutable and thread-safe, so a plug-in
/// may keep one in a <c>static readonly</c> field: that is the only state shared between executions, and it never
/// changes after parsing. Every validation still runs in its own engine (see <see cref="RecordValidator"/>).
/// </summary>
public sealed class ValidationScript
{
    /// <summary>Default file and resource name of the bundle.</summary>
    public const string DefaultName = "validation-rules.js";

    private readonly Lazy<Prepared<Script>> _prepared;

    private ValidationScript(string name, Func<string> readSource)
    {
        Name = name;
        _prepared = new Lazy<Prepared<Script>>(() => Prepare(name, readSource()), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Gets the name of the bundle, used in error locations.</summary>
    public string Name { get; }

    /// <summary>Gets the parsed bundle. Parses on first use.</summary>
    /// <exception cref="D365Exception"><c>validation.scriptFailed</c>: the bundle is missing or not valid JavaScript.</exception>
    internal Prepared<Script> Prepared => _prepared.Value;

    /// <summary>Creates the script from source text, for example the unsecure configuration of a step.</summary>
    /// <param name="source">The bundle.</param>
    /// <param name="name">The name used in error locations.</param>
    /// <returns>The script; parsed on first use.</returns>
    public static ValidationScript FromSource(string source, string name = DefaultName)
    {
        Guard.NotNull(source);
        return new ValidationScript(Guard.NotNull(name), () => source);
    }

    /// <summary>Creates the script from a resource embedded in an assembly, usually the plug-in assembly.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="resourceName">The manifest resource name.</param>
    /// <returns>The script; the resource is read and parsed on first use.</returns>
    public static ValidationScript FromEmbeddedResource(Assembly assembly, string resourceName = DefaultName)
    {
        Guard.NotNull(assembly);
        Guard.NotNull(resourceName);
        return new ValidationScript(resourceName, () => ReadResource(assembly, resourceName));
    }

    private static string ReadResource(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw ScriptErrors.Failed("resource.missing", null);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Prepared<Script> Prepare(string name, string source)
    {
        try
        {
            return Engine.PrepareScript(source, name);
        }
        catch (Exception exception) when (ScriptErrors.IsEngineFailure(exception))
        {
            throw ScriptErrors.Failed("script.invalid", exception);
        }
    }
}
