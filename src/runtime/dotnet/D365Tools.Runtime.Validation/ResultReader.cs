// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Jint;
using Jint.Native;
using Jint.Native.Json;
using Jint.Native.Object;

namespace D365Tools.Runtime.Validation;

/// <summary>Reads the JSON result of <c>d365Validation.validate</c> (contract version 1).</summary>
internal static class ResultReader
{
    public const int ContractVersion = 1;

    /// <summary>Reads the failures; throws keyed errors for an unknown table or a result that breaks the contract.</summary>
    public static IReadOnlyList<ValidationFailure> Read(Engine engine, JsValue result, string table)
    {
        var root = Parse(engine, result);
        if (Number(root, "version") != ContractVersion)
        {
            throw ScriptErrors.Failed("result.version");
        }

        if (!root.Get("known").Equals(JsBoolean.True))
        {
            throw new D365Exception(ValidationTextKeys.Validation.UnknownTable, new TranslationArgument("table", table));
        }

        var failures = root.Get("failures");
        return failures is JsArray list
            ? list.Select(ReadFailure).ToList()
            : throw ScriptErrors.Failed("result.failures");
    }

    private static ObjectInstance Parse(Engine engine, JsValue result)
    {
        var text = result.IsString() ? result.AsString() : throw ScriptErrors.Failed("result.notString");
        return new JsonParser(engine).Parse(text) as ObjectInstance ?? throw ScriptErrors.Failed("result.notObject");
    }

    private static double? Number(ObjectInstance value, string name)
    {
        var property = value.Get(name);
        return property.IsNumber() ? property.AsNumber() : null;
    }

    private static ValidationFailure ReadFailure(JsValue item)
    {
        var failure = item as ObjectInstance ?? throw ScriptErrors.Failed("failure.notObject");
        var key = failure.Get("key");
        var args = failure.Get("args") as ObjectInstance ?? throw ScriptErrors.Failed("failure.args");
        var field = failure.Get("field");
        if (!key.IsString() || key.AsString().Length == 0 || !(field.IsUndefined() || field.IsString()))
        {
            throw ScriptErrors.Failed("failure.keyOrField");
        }

        return new ValidationFailure(new TranslationKey(key.AsString()), ReadArguments(args), field.IsString() ? field.AsString() : null);
    }

    private static TranslationArguments ReadArguments(ObjectInstance args)
    {
        try
        {
            return TranslationArguments.Create(args.GetOwnPropertyKeys()
                .Select(name => new TranslationArgument(name.AsString(), ToClr(args.Get(name))))
                .ToArray());
        }
        catch (ArgumentException exception)
        {
            throw ScriptErrors.Failed("failure.argName", exception);
        }
    }

    private static object? ToClr(JsValue value)
    {
        if (value.IsString())
        {
            return value.AsString();
        }

        if (value.IsNumber())
        {
            return value.AsNumber();
        }

        if (value.IsBoolean())
        {
            return value.AsBoolean();
        }

        return value.IsNull() ? null : throw ScriptErrors.Failed("failure.argValue");
    }
}
