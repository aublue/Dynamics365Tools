// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Mcp.Tests.TestSupport;

/// <summary>
/// Builds SDK metadata objects as Dataverse returns them. Several properties have non-public setters in the SDK
/// (they are filled by deserialization), so they are set by reflection here.
/// </summary>
internal static class SdkMetadata
{
    public static T With<T>(this T target, string property, object? value)
        where T : notnull
    {
        // Setters declared in a base class are only reachable through the declaring type.
        var declaring = target.GetType().GetProperty(property)!.DeclaringType!;
        declaring.GetProperty(property)!.SetValue(target, value);
        return target;
    }

    public static Label Label(string text, int language = 1033) => new(text, language);

    public static EntityMetadata Entity(string name, Guid? id = null, params AttributeMetadata[] attributes) =>
        new EntityMetadata { LogicalName = name, MetadataId = id, DisplayName = Label(name + " label") }
            .With(nameof(EntityMetadata.Attributes), attributes);

    public static AttributeMetadata Column(string name, AttributeTypeCode type, Guid? id = null) =>
        new AttributeMetadata { LogicalName = name, MetadataId = id, DisplayName = Label(name + " label") }
            .With(nameof(AttributeMetadata.AttributeType), type);

    public static OrganizationResponse Response(params (string Key, object? Value)[] results)
    {
        var response = new OrganizationResponse();
        foreach (var (key, value) in results)
        {
            response.Results[key] = value;
        }

        return response;
    }
}
