// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Browser.Tests;

[TestClass]
public sealed class BrowserErrorKeysTests
{
    [TestMethod]
    public void Keys_MatchTheEnglishTexts()
    {
        var keys = Keys().Select(key => key.Value).Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(Texts().Keys.Order(StringComparer.Ordinal).ToArray(), keys);
    }

    [TestMethod]
    public void Keys_HaveTheDocumentedValues()
    {
        CollectionAssert.AreEquivalent(
            new[]
            {
                "browser.driver.nodeMissing", "browser.firefox.notInstalled", "browser.firefox.installFailed", "browser.firefox.startFailed",
                "browser.authentication.unsupported", "browser.page.navigationFailed", "browser.page.timeout", "browser.page.elementNotFound",
                "browser.target.invalid", "browser.target.partUnsupported", "browser.language.notProvisioned", "browser.language.failed",
                "browser.image.tooLarge", "browser.image.invalid",
            },
            Keys().Select(key => key.Value).ToArray());
    }

    [TestMethod]
    public void Texts_UseTheDocumentedPlaceholders()
    {
        var placeholders = Texts().ToDictionary(
            entry => entry.Key,
            entry => string.Join(',', Regex.Matches(entry.Value, "\\{([a-z]+)\\}").Select(match => match.Groups[1].Value)));

        Assert.AreEqual("variable", placeholders["browser.driver.nodeMissing"]);
        Assert.AreEqual("command", placeholders["browser.firefox.notInstalled"]);
        Assert.AreEqual("code", placeholders["browser.firefox.installFailed"]);
        Assert.AreEqual(string.Empty, placeholders["browser.firefox.startFailed"]);
        Assert.AreEqual("kind", placeholders["browser.authentication.unsupported"]);
        Assert.AreEqual("page", placeholders["browser.page.navigationFailed"]);
        Assert.AreEqual("seconds", placeholders["browser.page.timeout"]);
        Assert.AreEqual("element", placeholders["browser.page.elementNotFound"]);
        Assert.AreEqual("part,value", placeholders["browser.target.invalid"]);
        Assert.AreEqual("part,kind", placeholders["browser.target.partUnsupported"]);
        Assert.AreEqual("language", placeholders["browser.language.notProvisioned"]);
        Assert.AreEqual("status", placeholders["browser.language.failed"]);
        Assert.AreEqual("bytes", placeholders["browser.image.tooLarge"]);
        Assert.AreEqual(string.Empty, placeholders["browser.image.invalid"]);
    }

    private static IEnumerable<TranslationKey> Keys() =>
        typeof(BrowserErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (TranslationKey)field.GetValue(null)!);

    private static Dictionary<string, string> Texts()
    {
        using var stream = typeof(BrowserErrorKeys).Assembly.GetManifestResourceStream("D365Tools.Browser.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);
        var texts = new Dictionary<string, string>();
        Flatten(document.RootElement, string.Empty, texts);
        return texts;
    }

    private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> texts)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(element.GetString()), prefix);
            texts.Add(prefix, element.GetString()!);
            return;
        }

        foreach (var property in element.EnumerateObject())
        {
            Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name, texts);
        }
    }
}
