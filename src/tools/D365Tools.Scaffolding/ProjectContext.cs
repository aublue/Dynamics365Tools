// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>The <c>i18n</c> section of the configuration.</summary>
/// <param name="Source">The folder with the language files.</param>
/// <param name="Languages">The configured languages.</param>
/// <param name="DefaultLanguage">The language the others are checked against.</param>
/// <param name="KeysClass">The name of the generated C# keys class, if any.</param>
public sealed record I18nConfig(string Source, IReadOnlyList<string> Languages, string DefaultLanguage, string? KeysClass);

/// <summary>The <c>earlyBound</c> section of the configuration.</summary>
/// <param name="Snapshot">The folder with the metadata snapshot.</param>
/// <param name="Tables">The tables with early-bound types.</param>
/// <param name="CustomApis">The custom APIs with early-bound types.</param>
/// <param name="Namespace">The namespace of the generated C# types.</param>
public sealed record EarlyBoundConfig(string Snapshot, IReadOnlyList<string> Tables, IReadOnlyList<string> CustomApis, string Namespace);

/// <summary>The parts of <c>d365tools.config.json</c> that the scaffolding needs.</summary>
/// <param name="I18n">The translation settings, or <see langword="null"/> when absent.</param>
/// <param name="EarlyBound">The early-bound settings, or <see langword="null"/> when absent.</param>
public sealed record ProjectConfig(I18nConfig? I18n, EarlyBoundConfig? EarlyBound)
{
    /// <summary>Reads the configuration text.</summary>
    /// <param name="json">The file content.</param>
    /// <returns>The configuration.</returns>
    public static ProjectConfig Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new ProjectConfig(ReadI18n(Section(root, "i18n")), ReadEarlyBound(Section(root, "earlyBound")));
    }

    private static I18nConfig? ReadI18n(JsonElement? section)
    {
        var languages = Strings(section, "languages");
        if (section is null || languages.Count == 0)
        {
            return null;
        }

        var csharp = Section(section.Value, "csharp");
        return new I18nConfig(
            Text(section, "source") ?? "i18n",
            languages,
            Text(section, "defaultLanguage") ?? languages[0],
            Text(csharp, "keysClass"));
    }

    private static EarlyBoundConfig? ReadEarlyBound(JsonElement? section)
    {
        var ns = section is null ? null : Text(Section(section.Value, "csharp"), "namespace");
        return ns is null
            ? null
            : new EarlyBoundConfig(Text(section, "snapshot") ?? "metadata", Strings(section, "tables"), Strings(section, "customApis"), ns);
    }

    private static JsonElement? Section(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private static string? Text(JsonElement? parent, string name) =>
        parent is { } element && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static List<string> Strings(JsonElement? parent, string name) =>
        parent is { } element && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToList()
            : [];
}

/// <summary>A project made from the template: its files and its configuration.</summary>
public sealed class ProjectContext
{
    /// <summary>The folder of the plug-in project.</summary>
    public const string PluginsFolder = "backend/Plugins";

    /// <summary>The folder of the plug-in test project.</summary>
    public const string PluginTestsFolder = "backend/Plugins.Tests";

    /// <summary>The folder of the form scripts, one folder per table.</summary>
    public const string FormsFolder = "frontend/forms";

    /// <summary>The folder of the frontend tests.</summary>
    public const string FrontendTestsFolder = "frontend/test";

    /// <summary>The folder of the generated early-bound TypeScript forms.</summary>
    public const string GeneratedFormsFolder = "frontend/generated/earlybound/forms";

    /// <summary>The folder of the PCF controls.</summary>
    public const string PcfFolder = "pcf";

    /// <summary>Creates the context.</summary>
    /// <param name="files">The project files.</param>
    /// <param name="config">The configuration.</param>
    public ProjectContext(IProjectFiles files, ProjectConfig config)
    {
        Files = files;
        Config = config;
    }

    /// <summary>Gets the project files.</summary>
    public IProjectFiles Files { get; }

    /// <summary>Gets the configuration.</summary>
    public ProjectConfig Config { get; }

    /// <summary>Reads the configuration of a project.</summary>
    /// <param name="files">The project files.</param>
    /// <returns>The context.</returns>
    public static ProjectContext Open(IProjectFiles files)
    {
        try
        {
            return new ProjectContext(files, ProjectConfig.Parse(files.ReadAllText(ProjectRoot.ConfigFileName)));
        }
        catch (JsonException)
        {
            throw new D365Exception(ScaffoldErrorKeys.ConfigInvalid, new TranslationArgument("path", ProjectRoot.ConfigFileName));
        }
    }

    /// <summary>Gets the translation settings or fails with a keyed error.</summary>
    /// <returns>The settings.</returns>
    public I18nConfig RequireI18n() =>
        Config.I18n ?? throw new D365Exception(ScaffoldErrorKeys.ConfigSectionMissing, new TranslationArgument("section", "i18n"));

    /// <summary>Gets the early-bound settings or fails with a keyed error.</summary>
    /// <returns>The settings.</returns>
    public EarlyBoundConfig RequireEarlyBound() =>
        Config.EarlyBound ?? throw new D365Exception(ScaffoldErrorKeys.ConfigSectionMissing, new TranslationArgument("section", "earlyBound"));

    /// <summary>The root namespace of the plug-in project.</summary>
    /// <returns>The namespace.</returns>
    public string PluginsNamespace() => RootNamespace(PluginsFolder + "/Plugins.csproj");

    /// <summary>The root namespace of the plug-in test project.</summary>
    /// <returns>The namespace.</returns>
    public string PluginTestsNamespace() => RootNamespace(PluginTestsFolder + "/Plugins.Tests.csproj");

    private string RootNamespace(string projectFile) =>
        XDocument.Parse(Files.ReadAllText(projectFile)).Descendants("RootNamespace").Select(element => element.Value).FirstOrDefault()
            ?? throw new D365Exception(ScaffoldErrorKeys.ConfigSectionMissing, new TranslationArgument("section", projectFile + " RootNamespace"));
}
