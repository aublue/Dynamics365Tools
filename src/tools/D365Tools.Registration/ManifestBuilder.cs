// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Registration;

/// <summary>Builds the manifest from the registration attributes of an assembly loaded for inspection.</summary>
internal static class ManifestBuilder
{
    /// <summary>Builds the manifest.</summary>
    /// <param name="assembly">The assembly, loaded into a metadata-only context.</param>
    /// <returns>The manifest, sorted so that equal declarations give equal output.</returns>
    public static PluginManifest Build(Assembly assembly)
    {
        var name = assembly.GetName();
        var simpleName = name.Name!;
        var types = assembly.GetTypes()
            .Select(RegistrationAttributes.Read)
            .Where(declarations => declarations.IsRegistered)
            .OrderBy(declarations => declarations.Type.FullName, StringComparer.Ordinal)
            .ToList();
        var pluginTypes = types
            .Select(declarations => new PluginTypeEntry(TypeId(simpleName, declarations), declarations.Type.FullName!, StepBuilder.Build(simpleName, declarations)))
            .ToList();
        var customApis = types
            .Where(declarations => declarations.CustomApi != null)
            .Select(declarations => CustomApiBuilder.Build(declarations, TypeId(simpleName, declarations)))
            .OrderBy(api => api.UniqueName, StringComparer.Ordinal)
            .ToList();
        var entry = new AssemblyEntry(
            DeterministicId.Create("assembly:" + simpleName),
            simpleName,
            name.Version!.ToString(),
            string.IsNullOrEmpty(name.CultureName) ? "neutral" : name.CultureName,
            Token(name.GetPublicKeyToken()));
        return new PluginManifest(PluginManifest.CurrentFormatVersion, entry, pluginTypes, customApis);
    }

    private static Guid TypeId(string assembly, RegistrationAttributes declarations) =>
        DeterministicId.Create("type:" + assembly + "/" + declarations.Type.FullName);

    private static string? Token(byte[]? token) =>
        token is { Length: > 0 } ? Convert.ToHexStringLower(token) : null;
}

/// <summary>Builds the steps and images of one type.</summary>
internal static class StepBuilder
{
    private static readonly Dictionary<string, string> _imageProperties = new(StringComparer.Ordinal)
    {
        ["Create"] = "Id",
        ["SetState"] = "EntityMoniker",
        ["SetStateDynamicEntity"] = "EntityMoniker",
    };

    /// <summary>Builds the steps of a type, ordered by message, table and stage.</summary>
    /// <param name="assembly">The simple assembly name.</param>
    /// <param name="declarations">The attributes of the type.</param>
    /// <returns>The steps.</returns>
    public static IReadOnlyList<StepEntry> Build(string assembly, RegistrationAttributes declarations)
    {
        var typeName = declarations.Type.FullName!;
        var images = declarations.Images.ToList();
        var steps = declarations.Steps.Select(values => Step(assembly, typeName, values, images)).ToList();
        CheckImageSteps(typeName, images, steps);
        CheckDuplicates(typeName, steps);
        return steps
            .OrderBy(step => step.Entry.Message, StringComparer.Ordinal)
            .ThenBy(step => step.Entry.Table, StringComparer.Ordinal)
            .ThenBy(step => step.Stage)
            .Select(step => step.Entry)
            .ToList();
    }

    private static (StepEntry Entry, int Stage, string? DeclaredName) Step(string assembly, string typeName, AttributeValues values, List<AttributeValues> images)
    {
        var message = values.String("message") ?? string.Empty;
        var table = values.String("table");
        var stage = values.Int("stage", 0);
        var declaredName = values.String("Name");
        var id = DeterministicId.Create(string.Join('/', "step:" + assembly, typeName, message, table, stage.ToString(CultureInfo.InvariantCulture)));
        var filtering = values.Strings("FilteringAttributes");
        var entry = new StepEntry(
            id,
            declaredName ?? DefaultName(typeName, message, table),
            values.String("Description"),
            message,
            table,
            PlatformNames.Name(PlatformNames.Stages, stage, typeName, "Stage"),
            PlatformNames.Name(PlatformNames.Modes, values.Int("mode", 0), typeName, "Mode"),
            values.Int("ExecutionOrder", 1),
            filtering.Count > 0 ? filtering : null,
            values.Bool("AsyncAutoDelete"),
            PlatformNames.Name(PlatformNames.RunAs, values.Int("RunAs", 0), typeName, "RunAs"),
            values.String("RunAsUserKey"),
            values.String("ConfigurationKey"),
            images
                .Where(image => image.String("Step") is not { } step || step == declaredName)
                .Select(image => Image(id, message, typeName, image))
                .OrderBy(image => image.Name, StringComparer.Ordinal)
                .ToList());
        return (entry, stage, declaredName);
    }

    private static string DefaultName(string typeName, string message, string? table) =>
        table is null ? typeName + ": " + message : typeName + ": " + message + " of " + table;

    private static ImageEntry Image(Guid stepId, string message, string typeName, AttributeValues values)
    {
        var name = values.String("name") ?? string.Empty;
        return new ImageEntry(
            DeterministicId.Create("image:" + stepId.ToString("D") + "/" + name),
            name,
            name,
            PlatformNames.Name(PlatformNames.ImageTypes, values.Int("type", 0), typeName, "Type"),
            _imageProperties.GetValueOrDefault(message, "Target"),
            values.Strings("attributes"));
    }

    private static void CheckImageSteps(string typeName, List<AttributeValues> images, List<(StepEntry Entry, int Stage, string? DeclaredName)> steps)
    {
        foreach (var image in images)
        {
            if (image.String("Step") is { } step && !steps.Any(candidate => candidate.DeclaredName == step))
            {
                throw new D365Exception(
                    RegistrationErrorKeys.ImageStepUnknown,
                    new TranslationArgument("type", typeName),
                    new TranslationArgument("image", image.String("name")),
                    new TranslationArgument("step", step));
            }
        }
    }

    private static void CheckDuplicates(string typeName, List<(StepEntry Entry, int Stage, string? DeclaredName)> steps)
    {
        var duplicate = steps.GroupBy(step => step.Entry.Id).FirstOrDefault(group => group.Count() > 1);
        if (duplicate != null)
        {
            throw new D365Exception(
                RegistrationErrorKeys.StepDuplicate,
                new TranslationArgument("type", typeName),
                new TranslationArgument("step", duplicate.First().Entry.Name));
        }
    }
}

/// <summary>Builds the custom API of one type.</summary>
internal static class CustomApiBuilder
{
    /// <summary>Builds the custom API entry.</summary>
    /// <param name="declarations">The attributes of the type; <see cref="RegistrationAttributes.CustomApi"/> is set.</param>
    /// <param name="pluginTypeId">The id of the type.</param>
    /// <returns>The entry.</returns>
    public static CustomApiEntry Build(RegistrationAttributes declarations, Guid pluginTypeId)
    {
        var typeName = declarations.Type.FullName!;
        var api = declarations.CustomApi!;
        var uniqueName = api.String("uniqueName") ?? string.Empty;
        return new CustomApiEntry(
            DeterministicId.Create("customapi:" + uniqueName),
            uniqueName,
            pluginTypeId,
            api.String("DisplayName"),
            api.String("Description"),
            PlatformNames.Name(PlatformNames.BindingTypes, api.Int("BindingType", 0), typeName, "BindingType"),
            api.String("BoundTable"),
            api.Bool("IsFunction"),
            api.Bool("IsPrivate"),
            PlatformNames.Name(PlatformNames.StepTypes, api.Int("AllowedStepType", 0), typeName, "AllowedStepType"),
            api.String("ExecutePrivilegeName"),
            Fields(declarations.RequestParameters, "customapi-request:" + uniqueName + "/", typeName, value => value.Bool("IsOptional")),
            Fields(declarations.ResponseProperties, "customapi-response:" + uniqueName + "/", typeName, _ => null));
    }

    private static List<CustomApiFieldEntry> Fields(IEnumerable<AttributeValues> declarations, string idPrefix, string typeName, Func<AttributeValues, bool?> isOptional) =>
        declarations
            .Select(values =>
            {
                var name = values.String("name") ?? string.Empty;
                return new CustomApiFieldEntry(
                    DeterministicId.Create(idPrefix + name),
                    name,
                    PlatformNames.Name(PlatformNames.ParameterTypes, values.Int("type", 0), typeName, "Type"),
                    isOptional(values),
                    values.String("Table"),
                    values.String("DisplayName"),
                    values.String("Description"));
            })
            .OrderBy(field => field.UniqueName, StringComparer.Ordinal)
            .ToList();
}
