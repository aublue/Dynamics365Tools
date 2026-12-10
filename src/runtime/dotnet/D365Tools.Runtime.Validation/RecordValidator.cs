// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using Jint;
using Jint.Native;
using Jint.Native.Function;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Validation;

/// <summary>
/// Validates rows with the unified rules: converts the row to the record snapshot, calls
/// <c>d365Validation.validate(table, json)</c> of the bundle and returns the failures. Every call runs in a new Jint
/// engine with the limits of <see cref="ValidationLimits"/>, so nothing is shared between calls except the parsed
/// bundle. The class itself is cheap; create it per execution.
/// </summary>
public sealed class RecordValidator
{
    /// <summary>The global the bundle assigns its API to.</summary>
    public const string GlobalName = "d365Validation";

    private const string FunctionName = "validate";

    private readonly ValidationScript _script;
    private readonly ValidationLimits _limits;

    /// <summary>Creates a validator with the default limits.</summary>
    /// <param name="script">The rules bundle.</param>
    public RecordValidator(ValidationScript script)
        : this(script, ValidationLimits.Default)
    {
    }

    /// <summary>Creates a validator.</summary>
    /// <param name="script">The rules bundle.</param>
    /// <param name="limits">The engine limits.</param>
    public RecordValidator(ValidationScript script, ValidationLimits limits)
    {
        _script = Guard.NotNull(script);
        _limits = Guard.NotNull(limits);
    }

    /// <summary>Validates a row of the table it belongs to.</summary>
    /// <param name="row">The row: for an update the merged target and pre-image (<c>GetMerged&lt;T&gt;()</c>), for a create the target.</param>
    /// <returns>The failures in rule order; empty when the row is valid.</returns>
    /// <exception cref="D365Exception">
    /// <c>validation.unknownTable</c>: the bundle has no rules for the table. <c>validation.scriptFailed</c>: the
    /// bundle is broken, a rule threw or a limit was exceeded (details in the inner exception and the log).
    /// </exception>
    public IReadOnlyList<ValidationFailure> Validate(Entity row)
    {
        Guard.NotNull(row);
        return Validate(row.LogicalName, RecordSnapshot.ToJson(row));
    }

    /// <summary>Validates a row and throws the first failure as a keyed error.</summary>
    /// <param name="row">The row, as for <see cref="Validate(Entity)"/>.</param>
    /// <exception cref="D365Exception">The first failure (its key, values and the column as <c>field</c>), or an error of <see cref="Validate(Entity)"/>.</exception>
    public void ThrowIfInvalid(Entity row)
    {
        var failures = Validate(row);
        if (failures.Count > 0)
        {
            throw new D365Exception(failures[0].ToError());
        }
    }

    /// <summary>Validates a record snapshot given as JSON.</summary>
    internal IReadOnlyList<ValidationFailure> Validate(string table, string recordJson)
    {
        var prepared = _script.Prepared;
        var engine = CreateEngine();
        try
        {
            engine.Execute(prepared);
            var result = engine.Invoke(ValidateFunction(engine), table, recordJson);
            return ResultReader.Read(engine, result, table);
        }
        catch (Exception exception) when (ScriptErrors.IsEngineFailure(exception))
        {
            throw ScriptErrors.Failed("script.run", exception);
        }
    }

    private static JsValue ValidateFunction(Engine engine)
    {
        var api = engine.GetValue(GlobalName);
        var function = api.IsObject() ? api.AsObject().Get(FunctionName) : JsValue.Undefined;
        return function is Function ? function : throw ScriptErrors.Failed("global.missing");
    }

    private Engine CreateEngine()
    {
        return new Engine(options => options
            .TimeoutInterval(_limits.Timeout)
            .MaxStatements(_limits.MaxStatements)
            .LimitRecursion(_limits.MaxRecursionDepth)
            .LimitMemory(_limits.MaxMemoryBytes)
            .RegexTimeoutInterval(_limits.RegexTimeout));
    }
}
