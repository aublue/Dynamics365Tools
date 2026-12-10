// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace D365Tools.Analyzers.Registration;

/// <summary>Metadata names and platform values of the registration attributes in the plug-in runtime.</summary>
internal static class RegistrationNames
{
    public const string StepAttribute = "D365Tools.Runtime.Plugins.PluginStepAttribute";
    public const string ImageAttribute = "D365Tools.Runtime.Plugins.PluginImageAttribute";
    public const string CustomApiAttribute = "D365Tools.Runtime.Plugins.CustomApiAttribute";
    public const string PluginBase = "D365Tools.Runtime.Plugins.PluginBase";
    public const string Stage = "D365Tools.Runtime.Plugins.PluginStage";
    public const string Mode = "D365Tools.Runtime.Plugins.PluginMode";
    public const string Create = "Create";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const int MainOperation = 30;
    public const int PostOperation = 40;
    public const int Asynchronous = 1;
    public const int PreImage = 0;
    public const int PostImage = 1;
    public const int RunAsUser = 2;

    /// <summary>True when the attribute is of the given type (matched by name, the runtime is compiled into each plug-in).</summary>
    public static bool Is(AttributeData attribute, string name) =>
        attribute.AttributeClass?.ToDisplayString() == name;
}

/// <summary>The constructor and named arguments of an attribute, by parameter or property name.</summary>
internal sealed class AttributeArguments
{
    private readonly ImmutableDictionary<string, TypedConstant> _values;

    public AttributeArguments(AttributeData attribute)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, TypedConstant>(StringComparer.OrdinalIgnoreCase);
        var parameters = attribute.AttributeConstructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
        for (var index = 0; index < parameters.Length; index++)
        {
            builder[parameters[index].Name] = attribute.ConstructorArguments[index];
        }

        foreach (var named in attribute.NamedArguments)
        {
            builder[named.Key] = named.Value;
        }

        _values = builder.ToImmutable();
    }

    public string? String(string name) => Find(name)?.Value as string;

    public int Int(string name, int fallback) => Find(name)?.Value is int value ? value : fallback;

    public bool Bool(string name) => Find(name)?.Value is true;

    /// <summary>The number of array elements; 0 for a missing or null array.</summary>
    public int Count(string name) => Find(name) is { Kind: TypedConstantKind.Array, IsNull: false } array ? array.Values.Length : 0;

    private TypedConstant? Find(string name) => _values.TryGetValue(name, out var value) ? value : null;
}

/// <summary>One <c>[PluginStep]</c> declaration.</summary>
internal sealed class StepDeclaration
{
    public StepDeclaration(AttributeData attribute, Location location)
    {
        var arguments = new AttributeArguments(attribute);
        Message = arguments.String("message");
        Table = arguments.String("table");
        Stage = arguments.Int("stage", 0);
        Mode = arguments.Int("mode", 0);
        Name = arguments.String("Name");
        FilteringCount = arguments.Count("FilteringAttributes");
        AsyncAutoDelete = arguments.Bool("AsyncAutoDelete");
        RunAs = arguments.Int("RunAs", 0);
        RunAsUserKey = arguments.String("RunAsUserKey");
        Location = location;
    }

    public string? Message { get; }

    public string? Table { get; }

    public int Stage { get; }

    public int Mode { get; }

    public string? Name { get; }

    public int FilteringCount { get; }

    public bool AsyncAutoDelete { get; }

    public int RunAs { get; }

    public string? RunAsUserKey { get; }

    public Location Location { get; }

    /// <summary>The identity used for duplicate detection and the registration id: message, table and stage.</summary>
    public (string? Message, string? Table, int Stage) Identity => (Message, Table, Stage);

    /// <summary>A short description for messages, for example <c>Update account (stage 20)</c>.</summary>
    public string Describe() => Message + " " + (Table ?? "(no table)") + " (stage " + Stage + ")";
}

/// <summary>One <c>[PluginImage]</c> declaration.</summary>
internal sealed class ImageDeclaration
{
    public ImageDeclaration(AttributeData attribute, Location location)
    {
        var arguments = new AttributeArguments(attribute);
        Name = arguments.String("name");
        Type = arguments.Int("type", 0);
        AttributeCount = arguments.Count("attributes");
        Step = arguments.String("Step");
        Location = location;
    }

    public string? Name { get; }

    public int Type { get; }

    public int AttributeCount { get; }

    public string? Step { get; }

    public Location Location { get; }

    public bool HasPre => Type != RegistrationNames.PostImage;

    public bool HasPost => Type != RegistrationNames.PreImage;

    /// <summary>True when the image belongs to the step: no step name, or the step's name.</summary>
    public bool AppliesTo(StepDeclaration step) => Step == null || Step == step.Name;
}

/// <summary>The registration attributes of one class.</summary>
internal sealed class RegistrationModel
{
    private RegistrationModel(INamedTypeSymbol type, IReadOnlyList<StepDeclaration> steps, IReadOnlyList<ImageDeclaration> images, AttributeData? customApi)
    {
        Type = type;
        Steps = steps;
        Images = images;
        IsCustomApi = customApi != null;
        CustomApiName = customApi == null ? null : new AttributeArguments(customApi).String("uniqueName");
    }

    public INamedTypeSymbol Type { get; }

    public IReadOnlyList<StepDeclaration> Steps { get; }

    public IReadOnlyList<ImageDeclaration> Images { get; }

    public bool IsCustomApi { get; }

    /// <summary>The unique name of the custom API the class implements, or null.</summary>
    public string? CustomApiName { get; }

    /// <summary>True when the class declares steps or a custom API, so a registration check can be generated.</summary>
    public bool HasSteps => Steps.Count > 0 || IsCustomApi;

    /// <summary>True when the class declares any registration.</summary>
    public bool IsEmpty => Steps.Count == 0 && Images.Count == 0 && !IsCustomApi;

    /// <summary>Reads the registration attributes of a type.</summary>
    public static RegistrationModel Read(INamedTypeSymbol type)
    {
        var attributes = type.GetAttributes();
        var steps = Select(attributes, RegistrationNames.StepAttribute, (data, location) => new StepDeclaration(data, location));
        var images = Select(attributes, RegistrationNames.ImageAttribute, (data, location) => new ImageDeclaration(data, location));
        var customApi = attributes.FirstOrDefault(attribute => RegistrationNames.Is(attribute, RegistrationNames.CustomApiAttribute));
        return new RegistrationModel(type, steps, images, customApi);
    }

    /// <summary>The source location of an attribute application.</summary>
    public static Location LocationOf(AttributeData attribute) =>
        attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? Location.None;

    private static List<T> Select<T>(ImmutableArray<AttributeData> attributes, string name, Func<AttributeData, Location, T> create) =>
        attributes.Where(attribute => RegistrationNames.Is(attribute, name)).Select(attribute => create(attribute, LocationOf(attribute))).ToList();
}
