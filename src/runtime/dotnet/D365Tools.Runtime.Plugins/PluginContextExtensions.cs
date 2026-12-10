// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Typed access to the target, the entity images and the parameters of an execution context. Rows are returned as
/// early-bound types after checking their table. A missing or mismatching value throws a
/// <see cref="D365Exception"/> with a <c>plugin.*</c> key; the <c>TryGet</c> variants return false instead when the
/// value is absent.
/// </summary>
public static class PluginContextExtensions
{
    /// <summary>The name of the target input parameter.</summary>
    public const string TargetParameter = "Target";

    /// <summary>Returns the target row.</summary>
    /// <typeparam name="TEntity">The early-bound type of the target table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <returns>The target; changes to it change the target of the operation.</returns>
    /// <exception cref="D365Exception">
    /// <c>plugin.target.missing</c>, <c>plugin.target.notRow</c> or <c>plugin.target.wrongTable</c>.
    /// </exception>
    public static TEntity GetTarget<TEntity>(this IExecutionContext context)
        where TEntity : Entity, new()
    {
        var value = ReadTarget(context) ?? throw new D365Exception(PluginTextKeys.Plugin.Target.Missing);
        var row = value as Entity ?? throw new D365Exception(PluginTextKeys.Plugin.Target.NotRow);
        return RowConverter.Convert<TEntity>(row, TargetWrongTable);
    }

    /// <summary>Returns the target row, or false when there is no target row (no target, or a reference).</summary>
    /// <typeparam name="TEntity">The early-bound type of the target table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="target">The target, or null.</param>
    /// <returns>True when a target row was found.</returns>
    /// <exception cref="D365Exception"><c>plugin.target.wrongTable</c>: the row belongs to another table.</exception>
    public static bool TryGetTarget<TEntity>(this IExecutionContext context, out TEntity? target)
        where TEntity : Entity, new()
    {
        target = ReadTarget(context) is Entity row ? RowConverter.Convert<TEntity>(row, TargetWrongTable) : null;
        return target is not null;
    }

    /// <summary>Returns a reference to the target, whether the target is a reference (delete) or a row.</summary>
    /// <param name="context">The execution context.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="D365Exception"><c>plugin.target.missing</c>.</exception>
    public static EntityReference GetTargetReference(this IExecutionContext context)
    {
        return ReadTarget(context) switch
        {
            EntityReference reference => reference,
            Entity row => row.ToEntityReference(),
            _ => throw new D365Exception(PluginTextKeys.Plugin.Target.Missing),
        };
    }

    /// <summary>Returns a reference to the target after checking its table.</summary>
    /// <typeparam name="TEntity">The early-bound type of the target table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="D365Exception"><c>plugin.target.missing</c> or <c>plugin.target.wrongTable</c>.</exception>
    public static EntityReference GetTargetReference<TEntity>(this IExecutionContext context)
        where TEntity : Entity, new()
    {
        var reference = GetTargetReference(context);
        var expected = RowConverter.LogicalNameOf<TEntity>();
        if (!string.Equals(reference.LogicalName, expected, StringComparison.Ordinal))
        {
            throw new D365Exception(TargetWrongTable(expected, reference.LogicalName));
        }

        return reference;
    }

    /// <summary>Returns the pre-image registered under the default name <see cref="PluginImages.PreImage"/>.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <returns>The image.</returns>
    /// <exception cref="D365Exception"><c>plugin.preImage.missing</c> or <c>plugin.image.wrongTable</c>.</exception>
    public static TEntity GetPreImage<TEntity>(this IExecutionContext context)
        where TEntity : Entity, new()
    {
        return GetPreImage<TEntity>(context, PluginImages.PreImage);
    }

    /// <summary>Returns a pre-image by name.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The image name the step registered.</param>
    /// <returns>The image.</returns>
    /// <exception cref="D365Exception"><c>plugin.preImage.missing</c> or <c>plugin.image.wrongTable</c>.</exception>
    public static TEntity GetPreImage<TEntity>(this IExecutionContext context, string name)
        where TEntity : Entity, new()
    {
        return TryGetPreImage<TEntity>(context, name, out var image)
            ? image!
            : throw new D365Exception(PluginTextKeys.Plugin.PreImage.Missing, new TranslationArgument("name", name));
    }

    /// <summary>Returns the pre-image with the default name, or false when it is absent.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="image">The image, or null.</param>
    /// <returns>True when found.</returns>
    /// <exception cref="D365Exception"><c>plugin.image.wrongTable</c>.</exception>
    public static bool TryGetPreImage<TEntity>(this IExecutionContext context, out TEntity? image)
        where TEntity : Entity, new()
    {
        return TryGetPreImage(context, PluginImages.PreImage, out image);
    }

    /// <summary>Returns a pre-image by name, or false when it is absent.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The image name the step registered.</param>
    /// <param name="image">The image, or null.</param>
    /// <returns>True when found.</returns>
    /// <exception cref="D365Exception"><c>plugin.image.wrongTable</c>.</exception>
    public static bool TryGetPreImage<TEntity>(this IExecutionContext context, string name, out TEntity? image)
        where TEntity : Entity, new()
    {
        image = ReadImage<TEntity>(Guard.NotNull(context).PreEntityImages, name);
        return image is not null;
    }

    /// <summary>Returns the post-image registered under the default name <see cref="PluginImages.PostImage"/>.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <returns>The image.</returns>
    /// <exception cref="D365Exception"><c>plugin.postImage.missing</c> or <c>plugin.image.wrongTable</c>.</exception>
    public static TEntity GetPostImage<TEntity>(this IExecutionContext context)
        where TEntity : Entity, new()
    {
        return GetPostImage<TEntity>(context, PluginImages.PostImage);
    }

    /// <summary>Returns a post-image by name.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The image name the step registered.</param>
    /// <returns>The image.</returns>
    /// <exception cref="D365Exception"><c>plugin.postImage.missing</c> or <c>plugin.image.wrongTable</c>.</exception>
    public static TEntity GetPostImage<TEntity>(this IExecutionContext context, string name)
        where TEntity : Entity, new()
    {
        return TryGetPostImage<TEntity>(context, name, out var image)
            ? image!
            : throw new D365Exception(PluginTextKeys.Plugin.PostImage.Missing, new TranslationArgument("name", name));
    }

    /// <summary>Returns the post-image with the default name, or false when it is absent.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="image">The image, or null.</param>
    /// <returns>True when found.</returns>
    /// <exception cref="D365Exception"><c>plugin.image.wrongTable</c>.</exception>
    public static bool TryGetPostImage<TEntity>(this IExecutionContext context, out TEntity? image)
        where TEntity : Entity, new()
    {
        return TryGetPostImage(context, PluginImages.PostImage, out image);
    }

    /// <summary>Returns a post-image by name, or false when it is absent.</summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The image name the step registered.</param>
    /// <param name="image">The image, or null.</param>
    /// <returns>True when found.</returns>
    /// <exception cref="D365Exception"><c>plugin.image.wrongTable</c>.</exception>
    public static bool TryGetPostImage<TEntity>(this IExecutionContext context, string name, out TEntity? image)
        where TEntity : Entity, new()
    {
        image = ReadImage<TEntity>(Guard.NotNull(context).PostEntityImages, name);
        return image is not null;
    }

    /// <summary>
    /// Returns the state after an update without a round trip: a new row with the columns of the default pre-image,
    /// overlaid with the columns of the target.
    /// </summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <returns>The merged row; changes to it do not reach the target.</returns>
    /// <exception cref="D365Exception">The target or the pre-image is missing or belongs to another table.</exception>
    public static TEntity GetMerged<TEntity>(this IExecutionContext context)
        where TEntity : Entity, new()
    {
        return GetMerged<TEntity>(context, PluginImages.PreImage);
    }

    /// <summary>
    /// Returns the state after an update without a round trip: a new row with the columns of the named pre-image,
    /// overlaid with the columns of the target.
    /// </summary>
    /// <typeparam name="TEntity">The early-bound type of the table.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="preImageName">The name of the pre-image.</param>
    /// <returns>The merged row; changes to it do not reach the target.</returns>
    /// <exception cref="D365Exception">The target or the pre-image is missing or belongs to another table.</exception>
    public static TEntity GetMerged<TEntity>(this IExecutionContext context, string preImageName)
        where TEntity : Entity, new()
    {
        var target = GetTarget<TEntity>(context);
        var image = GetPreImage<TEntity>(context, preImageName);
        var merged = new TEntity();
        foreach (var attribute in image.Attributes)
        {
            merged.Attributes[attribute.Key] = attribute.Value;
        }

        foreach (var attribute in target.Attributes)
        {
            merged.Attributes[attribute.Key] = attribute.Value;
        }

        merged.Id = target.Id == Guid.Empty ? image.Id : target.Id;
        return merged;
    }

    /// <summary>Returns an input parameter, for example of a custom API.</summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The parameter name, from the generated request class.</param>
    /// <returns>The value.</returns>
    /// <exception cref="D365Exception"><c>plugin.input.missing</c> or <c>plugin.input.wrongType</c>.</exception>
    public static TValue GetInput<TValue>(this IExecutionContext context, string name)
    {
        return TryGetInput<TValue>(context, name, out var value)
            ? value!
            : throw new D365Exception(PluginTextKeys.Plugin.Input.Missing, new TranslationArgument("name", name));
    }

    /// <summary>Returns an input parameter, or false when it is absent or null.</summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value, or the default.</param>
    /// <returns>True when found.</returns>
    /// <exception cref="D365Exception"><c>plugin.input.wrongType</c>: the value has another type.</exception>
    public static bool TryGetInput<TValue>(this IExecutionContext context, string name, out TValue? value)
    {
        value = default;
        if (!Guard.NotNull(context).InputParameters.TryGetValue(name, out var raw) || raw is null)
        {
            return false;
        }

        value = raw is TValue typed ? typed : throw WrongInputType<TValue>(name, raw);
        return true;
    }

    /// <summary>Sets an output parameter, for example of a custom API.</summary>
    /// <param name="context">The execution context.</param>
    /// <param name="name">The parameter name, from the generated response class.</param>
    /// <param name="value">The value.</param>
    public static void SetOutput(this IExecutionContext context, string name, object? value)
    {
        Guard.NotNull(context).OutputParameters[Guard.NotNull(name)] = value;
    }

    private static object? ReadTarget(IExecutionContext context)
    {
        return Guard.NotNull(context).InputParameters.TryGetValue(TargetParameter, out var value) ? value : null;
    }

    private static TEntity? ReadImage<TEntity>(EntityImageCollection images, string name)
        where TEntity : Entity, new()
    {
        return images.TryGetValue(name, out var row) && row is not null
            ? RowConverter.Convert<TEntity>(row, (expected, actual) => ImageWrongTable(name, expected, actual))
            : null;
    }

    private static D365Error TargetWrongTable(string expected, string actual)
    {
        return new D365Error(
            PluginTextKeys.Plugin.Target.WrongTable,
            new TranslationArgument("expected", expected),
            new TranslationArgument("actual", actual));
    }

    private static D365Error ImageWrongTable(string name, string expected, string actual)
    {
        return new D365Error(
            PluginTextKeys.Plugin.Image.WrongTable,
            new TranslationArgument("name", name),
            new TranslationArgument("expected", expected),
            new TranslationArgument("actual", actual));
    }

    private static D365Exception WrongInputType<TValue>(string name, object value)
    {
        return new D365Exception(
            PluginTextKeys.Plugin.Input.WrongType,
            new TranslationArgument("name", name),
            new TranslationArgument("expected", typeof(TValue).Name),
            new TranslationArgument("actual", value.GetType().Name));
    }
}
