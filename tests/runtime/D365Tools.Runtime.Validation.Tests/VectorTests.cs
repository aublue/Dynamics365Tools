// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.Validation.Tests;

/// <summary>
/// Runs the shared vectors in <c>tests/validation-vectors</c> through Jint and the committed bundles. The TypeScript
/// tests run the same vectors against the rule sources and the same bundles, so both sides give identical results.
/// </summary>
[TestClass]
public sealed class VectorTests
{
    private static readonly string VectorDirectory = Path.Combine(AppContext.BaseDirectory, "validation-vectors");

    public static IEnumerable<object[]> VectorFiles() =>
        Directory.GetFiles(VectorDirectory, "*.json").Order(StringComparer.Ordinal).Select(path => new object[] { Path.GetFileName(path) });

    [TestMethod]
    public void VectorFiles_ArePresent()
    {
        Assert.IsGreaterThanOrEqualTo(2, VectorFiles().Count());
    }

    [TestMethod]
    [DynamicData(nameof(VectorFiles))]
    public void Cases_GiveTheExpectedFailures(string fileName)
    {
        using var document = Load(fileName);
        var root = document.RootElement;
        var validator = new RecordValidator(Bundles.Load(root.GetProperty("bundle").GetString()!));
        var cases = root.GetProperty("cases").EnumerateArray().ToList();

        var failures = cases.Select(vector => Run(validator, root.GetProperty("table").GetString()!, vector)).OfType<string>().ToList();

        Assert.IsNotEmpty(cases);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [DynamicData(nameof(VectorFiles))]
    public void Messages_HaveTheExpectedTexts(string fileName)
    {
        using var document = Load(fileName);
        var root = document.RootElement;
        var catalog = ValidationTextCatalog.Including(new InMemoryTranslationCatalog(ReadCatalog(root.GetProperty("catalog"))));
        var translator = new Translator(catalog, Substitute.For<ILanguageProvider>());
        var messages = root.GetProperty("messages").EnumerateArray().ToList();

        var failures = messages.SelectMany(message => new[] { "en", "de" }.Select(language => Translate(translator, message, language)))
            .OfType<string>()
            .ToList();

        Assert.IsNotEmpty(messages);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static JsonDocument Load(string fileName) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(VectorDirectory, fileName)));

    private static string? Run(RecordValidator validator, string defaultTable, JsonElement vector)
    {
        var table = vector.TryGetProperty("table", out var own) ? own.GetString()! : defaultTable;
        var known = !vector.TryGetProperty("known", out var flag) || flag.GetBoolean();
        var expected = known ? Describe(vector.GetProperty("expected")) : "unknown table " + table;
        string actual;
        try
        {
            actual = Describe(validator.Validate(table, vector.GetProperty("record").GetRawText()));
        }
        catch (D365Exception exception) when (exception.Error.Key == ValidationTextKeys.Validation.UnknownTable)
        {
            actual = "unknown table " + exception.Error.Arguments[0].Value;
        }

        return actual == expected
            ? null
            : $"{vector.GetProperty("description").GetString()}: expected {expected}, got {actual}";
    }

    private static string Describe(IEnumerable<ValidationFailure> failures) =>
        "[" + string.Join("; ", failures.Select(failure =>
            Describe(failure.Key.Value, failure.Field, failure.Arguments.Select(argument => (argument.Name, argument.Value))))) + "]";

    private static string Describe(JsonElement failures) =>
        "[" + string.Join("; ", failures.EnumerateArray().Select(failure => Describe(
            failure.GetProperty("key").GetString()!,
            failure.TryGetProperty("field", out var field) ? field.GetString() : null,
            failure.GetProperty("args").EnumerateObject().Select(argument => (argument.Name, ToClr(argument.Value)))))) + "]";

    private static string Describe(string key, string? field, IEnumerable<(string Name, object? Value)> arguments) =>
        key + "@" + (field ?? "-") + "{" + string.Join(",", arguments.OrderBy(argument => argument.Name, StringComparer.Ordinal)
            .Select(argument => argument.Name + "=" + Format(argument.Value))) + "}";

    private static string Format(object? value) => value switch
    {
        null => "null",
        string text => "\"" + text + "\"",
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        _ => "?" + value.GetType().Name,
    };

    private static object? ToClr(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    private static string? Translate(Translator translator, JsonElement message, string language)
    {
        var key = message.GetProperty("key").GetString()!;
        var arguments = TranslationArguments.Create(message.GetProperty("args").EnumerateObject()
            .Select(argument => new TranslationArgument(argument.Name, ToClr(argument.Value)))
            .ToArray());
        var expected = message.GetProperty(language).GetString();
        var actual = translator.Translate(language, new TranslationKey(key), arguments);
        return actual == expected ? null : $"{key} ({language}): expected '{expected}', got '{actual}'";
    }

    private static IEnumerable<TranslationEntry> ReadCatalog(JsonElement catalog) =>
        catalog.EnumerateObject().SelectMany(language => Flatten(language.Value, prefix: null)
            .Select(pair => new TranslationEntry(language.Name, new TranslationKey(pair.Key), pair.Value)));

    private static IEnumerable<KeyValuePair<string, string>> Flatten(JsonElement node, string? prefix) =>
        node.EnumerateObject().SelectMany(property =>
        {
            var key = prefix is null ? property.Name : prefix + "." + property.Name;
            return property.Value.ValueKind == JsonValueKind.String
                ? new[] { new KeyValuePair<string, string>(key, property.Value.GetString()!) }
                : Flatten(property.Value, key);
        });
}
