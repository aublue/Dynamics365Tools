// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;

namespace D365Tools.Registration;

/// <summary>The constructor and named arguments of one attribute, by parameter or property name (case-insensitive).</summary>
internal sealed class AttributeValues
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the arguments of an attribute.</summary>
    /// <param name="attribute">The attribute data.</param>
    public AttributeValues(CustomAttributeData attribute)
    {
        var parameters = attribute.Constructor.GetParameters();
        for (var index = 0; index < parameters.Length; index++)
        {
            _values[parameters[index].Name!] = Unwrap(attribute.ConstructorArguments[index].Value);
        }

        foreach (var named in attribute.NamedArguments)
        {
            _values[named.MemberName] = Unwrap(named.TypedValue.Value);
        }
    }

    /// <summary>A string value; <see langword="null"/> when missing or null.</summary>
    public string? String(string name) => Find(name) as string;

    /// <summary>An integer or enum value; <paramref name="fallback"/> when missing.</summary>
    public int Int(string name, int fallback) => Find(name) is int value ? value : fallback;

    /// <summary>A Boolean value; <see langword="false"/> when missing.</summary>
    public bool Bool(string name) => Find(name) is true;

    /// <summary>A string array, distinct and sorted ordinally; empty when missing or null.</summary>
    public IReadOnlyList<string> Strings(string name) =>
        Find(name) is string?[] values ? values.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() : [];

    private object? Find(string name) => _values.GetValueOrDefault(name);

    private static object? Unwrap(object? value) =>
        value is ReadOnlyCollection<CustomAttributeTypedArgument> array ? array.Select(item => item.Value as string).ToArray() : value;
}

/// <summary>The registration attributes declared on one type, matched by full name (the runtime is compiled into each plug-in).</summary>
internal sealed class RegistrationAttributes
{
    private const string Namespace = "D365Tools.Runtime.Plugins.";

    private readonly List<(string Name, AttributeValues Values)> _attributes;

    private RegistrationAttributes(Type type, List<(string Name, AttributeValues Values)> attributes)
    {
        Type = type;
        _attributes = attributes;
    }

    /// <summary>Gets the type.</summary>
    public Type Type { get; }

    /// <summary>Gets the <c>[PluginStep]</c> declarations.</summary>
    public IEnumerable<AttributeValues> Steps => Of("PluginStepAttribute");

    /// <summary>Gets the <c>[PluginImage]</c> declarations.</summary>
    public IEnumerable<AttributeValues> Images => Of("PluginImageAttribute");

    /// <summary>Gets the <c>[CustomApi]</c> declaration, if any.</summary>
    public AttributeValues? CustomApi => Of("CustomApiAttribute").FirstOrDefault();

    /// <summary>Gets the <c>[CustomApiRequestParameter]</c> declarations.</summary>
    public IEnumerable<AttributeValues> RequestParameters => Of("CustomApiRequestParameterAttribute");

    /// <summary>Gets the <c>[CustomApiResponseProperty]</c> declarations.</summary>
    public IEnumerable<AttributeValues> ResponseProperties => Of("CustomApiResponsePropertyAttribute");

    /// <summary>Gets a value indicating whether the type declares a step or a custom API.</summary>
    public bool IsRegistered => Steps.Any() || CustomApi != null;

    /// <summary>Reads the registration attributes of a type. Attributes from assemblies that cannot be resolved are skipped.</summary>
    /// <param name="type">The type, loaded for inspection only.</param>
    /// <returns>The attributes.</returns>
    public static RegistrationAttributes Read(Type type) =>
        new(type, type.GetCustomAttributesData()
            .Select(attribute => (Name: FullName(attribute), Data: attribute))
            .Where(attribute => attribute.Name?.StartsWith(Namespace, StringComparison.Ordinal) == true)
            .Select(attribute => (attribute.Name!.Substring(Namespace.Length), new AttributeValues(attribute.Data)))
            .ToList());

    private IEnumerable<AttributeValues> Of(string name) =>
        _attributes.Where(attribute => attribute.Name == name).Select(attribute => attribute.Values);

    private static string? FullName(CustomAttributeData attribute)
    {
        try
        {
            return attribute.AttributeType.FullName;
        }
        catch (FileNotFoundException)
        // Stryker disable once Block : without the block the method returns the default value, which is the same null.
        {
            // The attribute comes from a reference that is not next to the assembly (for example the SDK);
            // registration attributes are compiled into the plug-in assembly and always resolve.
            return null;
        }
    }
}
