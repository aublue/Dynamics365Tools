// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Registration;

/// <summary>Manifest names of the platform numbers used by the registration attributes.</summary>
internal static class PlatformNames
{
    public static readonly IReadOnlyDictionary<int, string> Stages = new Dictionary<int, string>
    {
        [10] = "preValidation",
        [20] = "preOperation",
        [30] = "mainOperation",
        [40] = "postOperation",
    };

    public static readonly IReadOnlyDictionary<int, string> Modes = new Dictionary<int, string>
    {
        [0] = "synchronous",
        [1] = "asynchronous",
    };

    public static readonly IReadOnlyDictionary<int, string> RunAs = new Dictionary<int, string>
    {
        [0] = "callingUser",
        [1] = "system",
        [2] = "user",
    };

    public static readonly IReadOnlyDictionary<int, string> ImageTypes = new Dictionary<int, string>
    {
        [0] = "pre",
        [1] = "post",
        [2] = "both",
    };

    public static readonly IReadOnlyDictionary<int, string> BindingTypes = new Dictionary<int, string>
    {
        [0] = "global",
        [1] = "entity",
        [2] = "entityCollection",
    };

    public static readonly IReadOnlyDictionary<int, string> StepTypes = new Dictionary<int, string>
    {
        [0] = "none",
        [1] = "asyncOnly",
        [2] = "syncAndAsync",
    };

    public static readonly IReadOnlyDictionary<int, string> ParameterTypes = new Dictionary<int, string>
    {
        [0] = "boolean",
        [1] = "dateTime",
        [2] = "decimal",
        [3] = "entity",
        [4] = "entityCollection",
        [5] = "entityReference",
        [6] = "float",
        [7] = "integer",
        [8] = "money",
        [9] = "picklist",
        [10] = "string",
        [11] = "stringArray",
        [12] = "guid",
    };

    /// <summary>Looks up the name of a value.</summary>
    /// <param name="names">The names.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The declaring type, for the error.</param>
    /// <param name="property">The attribute property, for the error.</param>
    /// <returns>The name.</returns>
    /// <exception cref="D365Exception">The value is unknown.</exception>
    public static string Name(IReadOnlyDictionary<int, string> names, int value, string type, string property) =>
        names.TryGetValue(value, out var name)
            ? name
            : throw new D365Exception(
                RegistrationErrorKeys.ValueUnknown,
                new TranslationArgument("type", type),
                new TranslationArgument("name", property),
                new TranslationArgument("value", value));
}
