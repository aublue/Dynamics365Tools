// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Registration.Tests;

[TestClass]
public sealed class DeterministicIdTests
{
    [TestMethod]
    public void Create_MatchesTheRfcVersion5Algorithm()
    {
        // The well-known DNS namespace and the version 5 UUID of "python.org" in it.
        var dns = new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        Assert.AreEqual(new Guid("886313e1-3b8a-5372-9b90-0c9aee199e5d"), DeterministicId.Create(dns, "python.org"));
    }

    [TestMethod]
    public void Create_UsesTheProjectNamespace_AndUtf8()
    {
        Assert.AreEqual(new Guid("8d3f6a52-1c0e-4b7a-9e25-6f4d2c8b1a90"), DeterministicId.Namespace);
        Assert.AreEqual(DeterministicId.Create(DeterministicId.Namespace, "step:ä"), DeterministicId.Create("step:ä"));
        Assert.AreNotEqual(DeterministicId.Create("step:a"), DeterministicId.Create("step:ä"));
    }

    [TestMethod]
    public void Create_SetsVersionAndVariant()
    {
        var text = DeterministicId.Create("x").ToString("D");

        Assert.AreEqual('5', text[14]);
        Assert.IsTrue("89ab".Contains(text[19], StringComparison.Ordinal), text);
    }
}

[TestClass]
public sealed class ManifestJsonTests
{
    private static PluginManifest Manifest() =>
        new(
            1,
            new AssemblyEntry(Guid.Empty, "A", "1.0.0.0", "neutral", null),
            [new PluginTypeEntry(Guid.Empty, "T", [])],
            []);

    [TestMethod]
    public void Serialize_IsIndentedCamelCaseWithLfAndWithoutNulls()
    {
        var text = ManifestJson.Serialize(Manifest());

        Assert.AreEqual(
            """
            {
              "formatVersion": 1,
              "assembly": {
                "id": "00000000-0000-0000-0000-000000000000",
                "name": "A",
                "version": "1.0.0.0",
                "culture": "neutral"
              },
              "pluginTypes": [
                {
                  "id": "00000000-0000-0000-0000-000000000000",
                  "typeName": "T",
                  "steps": []
                }
              ],
              "customApis": []
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            text);
    }

    [TestMethod]
    public void Serialize_DoesNotEscapeQuotesAndNonAscii()
    {
        var manifest = Manifest() with { Assembly = new AssemblyEntry(Guid.Empty, "Ä's <a>", "1.0.0.0", "neutral", null) };

        StringAssert.Contains(ManifestJson.Serialize(manifest), "\"name\": \"Ä's <a>\"", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("template-plugins")]
    [DataRow("sample-plugins")]
    public void Deserialize_ReadsCommittedManifests_BackToTheSameText(string folder)
    {
        var text = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, folder, "registration.json"));

        var manifest = ManifestJson.Deserialize(text);

        Assert.IsTrue(ManifestJson.AreEqual(text, ManifestJson.Serialize(manifest)));
    }

    [TestMethod]
    public void Deserialize_Null_IsAJsonError()
    {
        var error = Assert.ThrowsExactly<JsonException>(() => ManifestJson.Deserialize("null"));

        Assert.AreEqual("The manifest is empty.", error.Message);
    }

    [TestMethod]
    public void AreEqual_IgnoresCrLf_ButNothingElse()
    {
        Assert.IsTrue(ManifestJson.AreEqual("a\r\nb\n", "a\nb\n"));
        Assert.IsFalse(ManifestJson.AreEqual("a\nb", "a\nb\n"));
        Assert.IsFalse(ManifestJson.AreEqual("A\nb\n", "a\nb\n"));
    }
}

[TestClass]
public sealed class RegistrationErrorKeysTests
{
    [TestMethod]
    public void EveryKey_HasAnEnglishText()
    {
        var keys = typeof(RegistrationErrorKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => ((TranslationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        using var stream = typeof(RegistrationErrorKeys).Assembly.GetManifestResourceStream("D365Tools.Registration.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);

        CollectionAssert.AreEqual(keys, Flatten(document.RootElement, string.Empty).Order(StringComparer.Ordinal).ToArray());
    }

    private static IEnumerable<string> Flatten(JsonElement element, string prefix) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().SelectMany(property => Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name))
            : [prefix];
}
