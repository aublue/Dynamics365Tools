// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using D365Tools.Generators.I18n;
using D365Tools.Generators.I18n.Rules;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>What <c>dvt new i18n-key</c> asks for.</summary>
/// <param name="Key">The dotted translation key, for example <c>account.number.tooLong</c>.</param>
/// <param name="Texts">The text per language; every configured language needs one.</param>
public sealed record I18nKeyRequest(string Key, IReadOnlyDictionary<string, string> Texts);

/// <summary>
/// Inserts a key into the translation file of every configured language. The key and the placeholders are checked
/// with the rules of the generators, so the next <c>gen</c> run accepts the result.
/// </summary>
public static class I18nKeyScaffolder
{
    private static readonly JsonSerializerOptions _writeOptions = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Plans the edits.</summary>
    /// <param name="request">The request.</param>
    /// <param name="project">The project.</param>
    /// <returns>The plan.</returns>
    public static ScaffoldPlan Plan(I18nKeyRequest request, ProjectContext project)
    {
        var config = project.RequireI18n();
        var problem = KeyFormat.FindProblem(request.Key, config.KeysClass);
        if (problem is not null)
        {
            throw new D365Exception(ScaffoldErrorKeys.I18nKeyInvalid, new TranslationArgument("key", request.Key), new TranslationArgument("reason", problem));
        }

        CheckLanguages(request, config);
        CheckPlaceholders(request, config);
        var plan = new ScaffoldPlan(project.Files);
        foreach (var language in config.Languages)
        {
            var path = config.Source + "/" + language + ".json";
            plan.Edit(path, Insert(project, path, language, request.Key, request.Texts[language]));
        }

        return plan;
    }

    private static void CheckLanguages(I18nKeyRequest request, I18nConfig config)
    {
        var unknown = request.Texts.Keys.FirstOrDefault(language => !config.Languages.Contains(language));
        if (unknown is not null)
        {
            throw new D365Exception(ScaffoldErrorKeys.I18nLanguageUnknown, new TranslationArgument("language", unknown), new TranslationArgument("languages", string.Join(", ", config.Languages)));
        }

        var missing = config.Languages.FirstOrDefault(language => !request.Texts.ContainsKey(language));
        if (missing is not null)
        {
            throw new D365Exception(ScaffoldErrorKeys.I18nTextMissing, new TranslationArgument("language", missing));
        }
    }

    private static void CheckPlaceholders(I18nKeyRequest request, I18nConfig config)
    {
        var expected = Describe(request.Texts[config.DefaultLanguage]);
        foreach (var language in config.Languages)
        {
            var actual = Describe(request.Texts[language]);
            if (actual != expected)
            {
                throw new D365Exception(
                    ScaffoldErrorKeys.I18nPlaceholderMismatch,
                    new TranslationArgument("language", language),
                    new TranslationArgument("expected", expected),
                    new TranslationArgument("actual", actual));
            }
        }
    }

    private static string Describe(string text)
    {
        var names = Placeholders.Find(text);
        return names.Count == 0 ? "(none)" : string.Join(", ", names.Select(name => "{" + name + "}"));
    }

    private static string Insert(ProjectContext project, string path, string language, string key, string text)
    {
        var root = ReadRoot(project, path);
        var segments = key.Split('.');
        var parent = root;
        foreach (var segment in segments[..^1])
        {
            parent = Group(parent, segment, key, language);
        }

        var last = segments[^1];
        if (parent.ContainsKey(last))
        {
            throw new D365Exception(
                parent[last] is JsonObject ? ScaffoldErrorKeys.I18nKeyConflict : ScaffoldErrorKeys.I18nKeyExists,
                new TranslationArgument("key", key),
                new TranslationArgument("language", language));
        }

        parent.Insert(SortedIndex(parent, last), last, JsonValue.Create(text));
        return root.ToJsonString(_writeOptions) + "\n";
    }

    private static JsonObject ReadRoot(ProjectContext project, string path)
    {
        try
        {
            if (project.Files.Exists(path) && JsonNode.Parse(project.Files.ReadAllText(path).TrimStart('\uFEFF')) is JsonObject root)
            {
                return root;
            }
        }
        catch (JsonException)
        {
            // Reported below like any other unusable file.
        }

        throw new D365Exception(ScaffoldErrorKeys.I18nFileInvalid, new TranslationArgument("path", path));
    }

    private static JsonObject Group(JsonObject parent, string segment, string key, string language)
    {
        if (!parent.TryGetPropertyValue(segment, out var existing))
        {
            var created = new JsonObject();
            parent.Insert(SortedIndex(parent, segment), segment, created);
            return created;
        }

        return existing as JsonObject
            ?? throw new D365Exception(ScaffoldErrorKeys.I18nKeyConflict, new TranslationArgument("key", key), new TranslationArgument("language", language));
    }

    /// <summary>The index before the first sibling that sorts after the name; the end when none does.</summary>
    private static int SortedIndex(JsonObject parent, string name)
    {
        var index = 0;
        foreach (var sibling in parent)
        {
            // Stryker disable once Equality : the name is never equal to a sibling here, so > and >= behave the same.
            if (string.CompareOrdinal(sibling.Key, name) > 0)
            {
                return index;
            }

            index++;
        }

        return index;
    }
}
