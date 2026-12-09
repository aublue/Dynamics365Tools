// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Connection.Tests.Tokens;

[TestClass]
public sealed class TokenTests
{
    [TestMethod]
    public void AccessToken_KeepsValueAndExpiry()
    {
        var expires = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var token = new AccessToken("value", expires);

        Assert.AreEqual("value", token.Value);
        Assert.AreEqual(expires, token.ExpiresOn);
    }

    [TestMethod]
    public void AccessToken_ToString_NeverShowsValue()
    {
        var token = new AccessToken("super-secret-token", new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));

        Assert.AreEqual("AccessToken([redacted], expires 2030-01-02T03:04:05.0000000+00:00)", token.ToString());
        Assert.DoesNotContain("super-secret-token", $"{token}");
    }

    [TestMethod]
    public void AccessToken_EmptyValue_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new AccessToken(string.Empty, DateTimeOffset.UtcNow));
    }

    [TestMethod]
    [DataRow("https://contoso.crm4.dynamics.com/", "https://contoso.crm4.dynamics.com/.default")]
    [DataRow("https://contoso.crm.dynamics.com/main.aspx?appid=1", "https://contoso.crm.dynamics.com/.default")]
    [DataRow("https://contoso.crm.dynamics.com:8443", "https://contoso.crm.dynamics.com:8443/.default")]
    public void DataverseScope_For_UsesAuthorityOnly(string url, string expected)
    {
        Assert.AreEqual(expected, DataverseScope.For(new Uri(url)));
    }

    [TestMethod]
    public void DataverseScope_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DataverseScope.For(null!));
    }

    [TestMethod]
    public void ErrorKeys_AllHaveEnglishText_AndNoTextIsUnused()
    {
        var keys = typeof(ConnectionErrorKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => ((TranslationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        using var stream = typeof(ConnectionErrorKeys).Assembly.GetManifestResourceStream("D365Tools.Connection.i18n.en.json")!;
        using var document = JsonDocument.Parse(stream);
        var texts = Flatten(document.RootElement, string.Empty).Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(keys, texts);
    }

    private static IEnumerable<string> Flatten(JsonElement element, string prefix) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().SelectMany(property => Flatten(property.Value, prefix.Length == 0 ? property.Name : prefix + "." + property.Name))
            : [prefix];
}
