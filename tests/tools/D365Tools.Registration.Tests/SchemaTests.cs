// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Registration.Tests;

/// <summary>Keeps <c>schemas/plugin-registration.schema.json</c> in step with the manifest model and the platform names.</summary>
[TestClass]
public sealed class SchemaTests
{
    private static readonly JsonElement _schema = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin-registration.schema.json")));

    private static JsonElement Definition(string name) => name.Length == 0 ? _schema : _schema.GetProperty("$defs").GetProperty(name);

    private static string[] Names(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).Order(StringComparer.Ordinal).ToArray();

    [TestMethod]
    [DataRow("", typeof(PluginManifest))]
    [DataRow("assembly", typeof(AssemblyEntry))]
    [DataRow("pluginType", typeof(PluginTypeEntry))]
    [DataRow("step", typeof(StepEntry))]
    [DataRow("image", typeof(ImageEntry))]
    [DataRow("customApi", typeof(CustomApiEntry))]
    [DataRow("customApiField", typeof(CustomApiFieldEntry))]
    public void Definition_ListsTheRecordProperties_AndRequiresTheNonNullableOnes(string definition, Type record)
    {
        var parameters = record.GetConstructors().Single().GetParameters();
        var nullability = new NullabilityInfoContext();
        var element = Definition(definition);

        CollectionAssert.AreEqual(
            parameters.Select(parameter => JsonNamingPolicy.CamelCase.ConvertName(parameter.Name!)).Order(StringComparer.Ordinal).ToArray(),
            element.GetProperty("properties").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(
            parameters
                .Where(parameter => nullability.Create(parameter).WriteState == NullabilityState.NotNull)
                .Select(parameter => JsonNamingPolicy.CamelCase.ConvertName(parameter.Name!))
                .Order(StringComparer.Ordinal)
                .ToArray(),
            Names(element.GetProperty("required")));
        Assert.IsFalse(element.GetProperty("additionalProperties").GetBoolean());
    }

    [TestMethod]
    public void Enums_MatchThePlatformNames()
    {
        var expected = new Dictionary<(string, string), IReadOnlyDictionary<int, string>>
        {
            [("step", "stage")] = PlatformNames.Stages,
            [("step", "mode")] = PlatformNames.Modes,
            [("step", "runAs")] = PlatformNames.RunAs,
            [("image", "type")] = PlatformNames.ImageTypes,
            [("customApi", "bindingType")] = PlatformNames.BindingTypes,
            [("customApi", "allowedStepType")] = PlatformNames.StepTypes,
            [("customApiField", "type")] = PlatformNames.ParameterTypes,
        };

        foreach (var ((definition, property), names) in expected)
        {
            CollectionAssert.AreEqual(
                names.Values.Order(StringComparer.Ordinal).ToArray(),
                Names(Definition(definition).GetProperty("properties").GetProperty(property).GetProperty("enum")),
                definition + "." + property);
        }
    }

    [TestMethod]
    public void FormatVersion_IsTheCurrentOne()
    {
        Assert.AreEqual(PluginManifest.CurrentFormatVersion, _schema.GetProperty("properties").GetProperty("formatVersion").GetProperty("const").GetInt32());
    }
}
