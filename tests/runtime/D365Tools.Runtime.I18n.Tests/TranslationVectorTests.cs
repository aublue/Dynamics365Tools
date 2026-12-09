// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.I18n.Tests;

/// <summary>Runs the shared vectors in <c>tests/i18n-vectors</c> (also used by the TypeScript implementation).</summary>
[TestClass]
public sealed class TranslationVectorTests
{
    private static readonly string VectorDirectory = Path.Combine(AppContext.BaseDirectory, "i18n-vectors");

    public static IEnumerable<object[]> VectorFiles() =>
        Directory.GetFiles(VectorDirectory, "*.json").Order(StringComparer.Ordinal).Select(path => new object[] { Path.GetFileName(path) });

    [TestMethod]
    public void VectorFiles_ArePresent()
    {
        Assert.IsGreaterThanOrEqualTo(2, VectorFiles().Count());
    }

    [TestMethod]
    [DynamicData(nameof(VectorFiles))]
    public void Vectors_ProduceExpectedText(string fileName)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(VectorDirectory, fileName)));
        var root = document.RootElement;
        var translator = new Translator(
            new InMemoryTranslationCatalog(ReadCatalog(root.GetProperty("catalog"))),
            Substitute.For<ILanguageProvider>());
        var cases = root.GetProperty("cases").EnumerateArray().ToList();

        var failures = cases.Select(element => Run(translator, element)).OfType<string>().ToList();

        Assert.IsNotEmpty(cases);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static string? Run(Translator translator, JsonElement element)
    {
        var language = element.GetProperty("language").GetString();
        var key = new TranslationKey(element.GetProperty("key").GetString()!);
        var expected = element.GetProperty("expected").GetString();
        var actual = translator.Translate(language, key, ReadArguments(element.GetProperty("params")));
        return actual == expected
            ? null
            : $"{element.GetProperty("description").GetString()}: expected '{expected}', got '{actual}'";
    }

    private static IEnumerable<TranslationEntry> ReadCatalog(JsonElement catalog) =>
        catalog.EnumerateObject().SelectMany(language => Flatten(language.Value, prefix: null)
            .Select(pair => new TranslationEntry(language.Name, new TranslationKey(pair.Key), pair.Value)));

    private static IEnumerable<KeyValuePair<string, string>> Flatten(JsonElement node, string? prefix) =>
        node.EnumerateObject().SelectMany(property =>
        {
            var key = prefix is null ? property.Name : prefix + "." + property.Name;
            return property.Value.ValueKind == JsonValueKind.Object
                ? Flatten(property.Value, key)
                : [new KeyValuePair<string, string>(key, property.Value.GetString()!)];
        });

    private static TranslationArguments ReadArguments(JsonElement parameters) =>
        TranslationArguments.Create(
            parameters.EnumerateObject().Select(property => new TranslationArgument(property.Name, ReadValue(property.Value))).ToArray());

    private static object? ReadValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        _ => throw new InvalidDataException($"Unsupported parameter kind {value.ValueKind}."),
    };
}
