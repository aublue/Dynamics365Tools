// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Reads Web API JSON into SDK types by property name, which is how the Web API names the properties of metadata and
/// message responses (<see cref="EntityMetadata"/>, <see cref="AttributeMetadata"/>, <see cref="Label"/> …).
/// <c>@odata.type</c> selects the derived type (<c>#Microsoft.Dynamics.CRM.StringAttributeMetadata</c>), non-public
/// setters are used like the SDK's own deserializer does, and properties the SDK type does not know or cannot take
/// are skipped.
/// </summary>
internal static class SdkJsonReader
{
    private const string TypeAnnotation = "@odata.type";

    private const string CollectionInterface = "ICollection`1";

    private static readonly Dictionary<Type, Func<JsonValue, object>> Scalars = new()
    {
        [typeof(string)] = value => value.GetValue<string>(),
        [typeof(Guid)] = value => Guid.Parse(value.GetValue<string>()),
        [typeof(bool)] = value => value.GetValue<bool>(),
        [typeof(int)] = value => value.GetValue<int>(),
        [typeof(long)] = value => value.GetValue<long>(),
        [typeof(double)] = value => value.GetValue<double>(),
        [typeof(decimal)] = value => value.GetValue<decimal>(),
        [typeof(DateTime)] = value => DateTime.Parse(value.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
        [typeof(byte[])] = value => Convert.FromBase64String(value.GetValue<string>()),
    };

    private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> Properties = new();

    /// <summary>Reads a value.</summary>
    /// <param name="node">The JSON.</param>
    /// <param name="type">The SDK type.</param>
    /// <returns>The value, or <see langword="null"/> when the JSON is null or cannot be read as the type.</returns>
    public static object? Read(JsonNode? node, Type type)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        return node switch
        {
            JsonValue value => ReadValue(value, target),
            JsonArray array => ReadArray(array, target),
            JsonObject json => ReadObject(json, target),
            _ => null,
        };
    }

    private static object? ReadValue(JsonValue value, Type type)
    {
        try
        {
            return Scalars.TryGetValue(type, out var read) ? read(value)
                : type.IsEnum ? ReadEnum(value, type)
                : null;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        // Stryker disable once Block : an empty catch block also returns null, so both mutants behave the same.
        {
            return null;
        }
    }

    private static object? ReadEnum(JsonValue value, Type type) =>
        value.GetValueKind() == JsonValueKind.Number ? Enum.ToObject(type, value.GetValue<int>())
            : Enum.TryParse(type, value.GetValue<string>(), out var parsed) ? parsed
            : null;

    private static object? ReadArray(JsonArray array, Type type)
    {
        if (type.IsArray)
        {
            var element = type.GetElementType()!;
            var result = Array.CreateInstance(element, array.Count);
            for (var index = 0; index < array.Count; index++)
            {
                result.SetValue(Read(array[index], element), index);
            }

            return result;
        }

        return ReadCollection(array, type);
    }

    private static object? ReadCollection(JsonArray array, Type type)
    {
        var element = type.GetInterface(CollectionInterface)?.GetGenericArguments()[0];
        if (element is null || type.IsAbstract || type.IsInterface)
        {
            return null;
        }

        var collection = Create(type);
        var add = type.GetMethod("Add", [element])!;
        foreach (var item in array)
        {
            add.Invoke(collection, [Read(item, element)]);
        }

        return collection;
    }

    private static object? ReadObject(JsonObject json, Type type)
    {
        if (type == typeof(DeletedMetadataCollection))
        {
            return ReadDeleted(json);
        }

        var actual = Resolve(json, type);
        if (actual.IsAbstract || actual == typeof(object))
        {
            return null;
        }

        var instance = Create(actual);
        var properties = Properties.GetOrAdd(actual, Settable);
        foreach (var (name, node) in json)
        {
            if (properties.TryGetValue(name, out var property) && Read(node, property.PropertyType) is { } value)
            {
                property.SetValue(instance, value);
            }
        }

        return instance;
    }

    private static Type Resolve(JsonObject json, Type type)
    {
        var annotation = (json[TypeAnnotation] as JsonValue)?.GetValue<string>();
        var derived = annotation is null ? null : type.Assembly.GetType(type.Namespace + "." + annotation[(annotation.LastIndexOf('.') + 1)..]);
        return derived is not null && type.IsAssignableFrom(derived) ? derived : type;
    }

    private static object Create(Type type) =>
        type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes) is { } constructor
            ? constructor.Invoke(null)
            : RuntimeHelpers.GetUninitializedObject(type);

    // The most derived property wins when a type hides an inherited one.
    // GetProperties lists the declaring type's properties before inherited ones.
    private static Dictionary<string, PropertyInfo> Settable(Type type)
    {
        var properties = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.GetSetMethod(nonPublic: true) is not null))
        {
            properties.TryAdd(property.Name, property);
        }

        return properties;
    }

    // The Web API writes the deleted metadata as parallel key and value lists.
    private static DeletedMetadataCollection ReadDeleted(JsonObject json)
    {
        var deleted = new DeletedMetadataCollection();
        var keys = json["Keys"] as JsonArray ?? [];
        var values = json["Values"] as JsonArray ?? [];
        for (var index = 0; index < Math.Min(keys.Count, values.Count); index++)
        {
            if (Read(keys[index], typeof(DeletedMetadataFilters)) is DeletedMetadataFilters filter)
            {
                deleted.Add(filter, (DataCollection<Guid>)Read(values[index], typeof(DataCollection<Guid>))!);
            }
        }

        return deleted;
    }
}
