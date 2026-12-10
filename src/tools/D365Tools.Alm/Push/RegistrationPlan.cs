// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Alm.Push;

/// <summary>What a plan item does.</summary>
public enum PlanAction
{
    /// <summary>Create the record.</summary>
    Create,

    /// <summary>Update the listed fields.</summary>
    Update,

    /// <summary>Delete the record.</summary>
    Delete,
}

/// <summary>One change of a registration.</summary>
/// <param name="Action">The action.</param>
/// <param name="Kind">The record kind: <c>assembly</c>, <c>type</c>, <c>step</c> or <c>image</c>.</param>
/// <param name="Id">The record id.</param>
/// <param name="Name">The record name.</param>
/// <param name="Fields">For updates, the fields that differ; otherwise empty.</param>
public sealed record PlanItem(PlanAction Action, string Kind, Guid Id, string Name, IReadOnlyList<string> Fields)
{
    /// <summary>The one-line text form, for example <c>update step Account: create (…): rank</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        var text = $"{Action.ToString().ToLowerInvariant()} {Kind} {Name} ({Id:D})";
        return Fields.Count == 0 ? text : text + ": " + string.Join(", ", Fields);
    }
}

/// <summary>
/// Compares a desired registration with the actual one. Assemblies and types are created or updated, never deleted
/// (a type may carry a custom API); steps and images that are not desired are deleted. Images of a deleted step go with it.
/// </summary>
internal static class RegistrationPlanner
{
    private static readonly (string Name, Func<AssemblyRow, object?> Value)[] _assemblyFields =
    [
        ("version", row => row.Version),
        ("culture", row => row.Culture),
        ("publicKeyToken", row => row.PublicKeyToken),
    ];

    private static readonly (string Name, Func<StepRow, object?> Value)[] _stepFields =
    [
        ("name", row => row.Name),
        ("description", row => row.Description),
        ("pluginType", row => row.TypeId),
        ("message", row => row.Message),
        ("table", row => row.Table),
        ("stage", row => row.Stage),
        ("mode", row => row.Mode),
        ("rank", row => row.Rank),
        ("filteringAttributes", row => row.FilteringAttributes),
        ("asyncAutoDelete", row => row.AsyncAutoDelete),
    ];

    private static readonly (string Name, Func<ImageRow, object?> Value)[] _imageFields =
    [
        ("name", row => row.Name),
        ("entityAlias", row => row.Alias),
        ("imageType", row => row.Type),
        ("messagePropertyName", row => row.MessageProperty),
        ("attributes", row => row.Attributes),
    ];

    /// <summary>Plans the changes.</summary>
    /// <param name="desired">The desired registration (with an assembly).</param>
    /// <param name="actual">The actual registration.</param>
    /// <returns>The changes: assembly, types, deleted steps and images, created or updated steps and images.</returns>
    public static IReadOnlyList<PlanItem> Plan(RegistrationState desired, RegistrationState actual)
    {
        var deletedSteps = actual.Steps.Where(step => !desired.Steps.Any(wanted => wanted.Id == step.Id)).ToList();
        var survivingImages = actual.Images.Where(image => !deletedSteps.Any(step => step.Id == image.StepId)).ToList();
        return
        [
            .. PlanAssembly(desired.Assembly!, actual.Assembly),
            .. desired.Types.Where(type => !actual.Types.Any(found => found.Id == type.Id)).Select(type => Item(PlanAction.Create, "type", type.Id, type.TypeName)),
            .. deletedSteps.Select(step => Item(PlanAction.Delete, "step", step.Id, step.Name)),
            .. survivingImages.Where(image => !desired.Images.Any(wanted => wanted.Id == image.Id)).Select(image => Item(PlanAction.Delete, "image", image.Id, image.Name)),
            .. Upserts(desired.Steps, actual.Steps, step => step.Id, step => step.Name, _stepFields, "step"),
            .. Upserts(desired.Images, actual.Images, image => image.Id, image => image.Name, _imageFields, "image"),
        ];
    }

    private static IEnumerable<PlanItem> PlanAssembly(AssemblyRow desired, AssemblyRow? actual)
    {
        if (actual is null)
        {
            return [Item(PlanAction.Create, "assembly", desired.Id, desired.Name)];
        }

        var fields = Differences(desired, actual, _assemblyFields);
        if (desired.ContentHash is not null && desired.ContentHash != actual.ContentHash)
        {
            fields.Add("content");
        }

        return fields.Count == 0 ? [] : [new PlanItem(PlanAction.Update, "assembly", desired.Id, desired.Name, fields)];
    }

    private static IEnumerable<PlanItem> Upserts<T>(
        IReadOnlyList<T> desired,
        IReadOnlyList<T> actual,
        Func<T, Guid> id,
        Func<T, string> name,
        (string Name, Func<T, object?> Value)[] fields,
        string kind)
    {
        foreach (var wanted in desired)
        {
            var found = actual.FirstOrDefault(row => id(row) == id(wanted));
            var differences = found is null ? null : Differences(wanted, found, fields);
            if (differences is null)
            {
                yield return Item(PlanAction.Create, kind, id(wanted), name(wanted));
            }
            else if (differences.Count > 0)
            {
                yield return new PlanItem(PlanAction.Update, kind, id(wanted), name(wanted), differences);
            }
        }
    }

    private static List<string> Differences<T>(T desired, T actual, (string Name, Func<T, object?> Value)[] fields) =>
        fields.Where(field => !Equals(field.Value(desired), field.Value(actual))).Select(field => field.Name).ToList();

    private static PlanItem Item(PlanAction action, string kind, Guid id, string name) => new(action, kind, id, name, []);
}
