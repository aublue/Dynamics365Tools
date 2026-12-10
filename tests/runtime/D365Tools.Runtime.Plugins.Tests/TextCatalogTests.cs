// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using D365Tools.Runtime.I18n;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class TextCatalogTests
{
    private static readonly string[] Languages = { "en", "de" };

    private static IEnumerable<TranslationKey> AllKeys(Type type)
    {
        var own = type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(TranslationKey))
            .Select(field => (TranslationKey)field.GetValue(null)!);
        return own.Concat(type.GetNestedTypes().SelectMany(AllKeys));
    }

    private static string[] Placeholders(string text)
    {
        return Regex.Matches(text, "\\{([A-Za-z0-9_]+)\\}").Select(match => match.Groups[1].Value).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    [TestMethod]
    public void EveryKey_HasATextInEveryLanguage_WithTheSamePlaceholders()
    {
        var keys = AllKeys(typeof(PluginTextKeys)).ToList();

        Assert.AreEqual(21, keys.Count);
        foreach (var key in keys)
        {
            StringAssert.StartsWith(key.Value, "plugin.");
            var texts = Languages.Select(language =>
            {
                Assert.IsTrue(PluginTextCatalog.Instance.TryGetTemplate(language, key, out var text), key + " in " + language);
                return text!;
            }).ToArray();
            CollectionAssert.AreEqual(Placeholders(texts[0]), Placeholders(texts[1]), key.Value);
            Assert.IsTrue(texts.All(text => text.Length > 10), key.Value);
            Assert.AreNotEqual(texts[0], texts[1], key.Value);
        }
    }

    [TestMethod]
    public void DefaultLanguage_IsEnglish()
    {
        Assert.AreEqual("en", PluginTextCatalog.DefaultLanguage);
    }

    [TestMethod]
    public void Mapper_NullArguments_Throw()
    {
        var execution = Executions.Create(new PluginContextBuilder().Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => PluginErrorMapper.Map(null!, new InvalidOperationException()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginErrorMapper.Map(execution, null!));
    }

    [TestMethod]
    public void Mapper_WorksWithoutTheBaseClass()
    {
        var services = new PluginServices()
            .Add<IPluginLog>(_ => Substitute.For<IPluginLog>())
            .Add(_ => PluginTextCatalog.Instance)
            .Add<ILanguageProvider>(_ => Substitute.For<ILanguageProvider>());
        var context = new PluginContextBuilder().Build();
        var execution = Executions.Create(new FakeServiceProvider(context), services);

        var mapped = PluginErrorMapper.Map(execution, new InvalidOperationException());

        StringAssert.Contains(mapped.Message, context.CorrelationId + ". (plugin.unexpected)");
    }
}
