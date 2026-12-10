// SPDX-License-Identifier: MIT

using System.Linq;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Storage;

/// <summary>Copies rows and mutable SDK values, so callers and the store never share instances.</summary>
internal static class RowCopy
{
    public static Entity Clone(Entity source)
    {
        var copy = new Entity(source.LogicalName, source.Id);
        foreach (var attribute in source.Attributes)
        {
            copy[attribute.Key] = Value(attribute.Value);
        }

        return copy;
    }

    public static object? Value(object? value)
    {
        return value switch
        {
            EntityReference reference => new EntityReference(reference.LogicalName, reference.Id) { Name = reference.Name },
            OptionSetValue option => new OptionSetValue(option.Value),
            Money money => new Money(money.Value),
            OptionSetValueCollection options => new OptionSetValueCollection(options.Select(option => new OptionSetValue(option.Value)).ToList()),
            byte[] bytes => bytes.Clone(),
            _ => value,
        };
    }
}
