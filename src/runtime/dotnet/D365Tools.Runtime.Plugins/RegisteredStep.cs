// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// One step a plug-in class is registered for, as declared by its <see cref="PluginStepAttribute"/> (with the
/// <see cref="PluginImageAttribute"/> images of the step) or <see cref="CustomApiAttribute"/>. The registration
/// check generator emits these from the attributes; see <see cref="ContextExpectation.Registered"/>.
/// </summary>
public sealed class RegisteredStep
{
    /// <summary>Creates a step.</summary>
    /// <param name="message">The message name, for example <see cref="PluginMessage.Update"/>.</param>
    /// <param name="table">The logical name of the table, or null for a message-only step (any table).</param>
    /// <param name="stage">The pipeline stage.</param>
    /// <param name="mode">The execution mode, or null when any mode is accepted.</param>
    /// <param name="preImages">The names of the pre-images the step provides, or null for none.</param>
    /// <param name="postImages">The names of the post-images the step provides, or null for none.</param>
    public RegisteredStep(
        string message,
        string? table,
        PluginStage stage,
        PluginMode? mode,
        string[]? preImages = null,
        string[]? postImages = null)
    {
        Message = Guard.NotNullOrEmpty(message);
        Table = string.IsNullOrEmpty(table) ? null : table;
        Stage = stage;
        Mode = mode;
        PreImages = preImages ?? Array.Empty<string>();
        PostImages = postImages ?? Array.Empty<string>();
    }

    /// <summary>Gets the message name.</summary>
    public string Message { get; }

    /// <summary>Gets the logical name of the table, or null when the step accepts any table.</summary>
    public string? Table { get; }

    /// <summary>Gets the pipeline stage.</summary>
    public PluginStage Stage { get; }

    /// <summary>Gets the execution mode, or null when any mode is accepted.</summary>
    public PluginMode? Mode { get; }

    /// <summary>Gets the names of the pre-images the step provides.</summary>
    public IReadOnlyList<string> PreImages { get; }

    /// <summary>Gets the names of the post-images the step provides.</summary>
    public IReadOnlyList<string> PostImages { get; }

    /// <summary>The main operation of a custom API: its message in <see cref="PluginStage.MainOperation"/>, any table and mode.</summary>
    /// <param name="uniqueName">The unique name of the custom API.</param>
    /// <returns>The step.</returns>
    public static RegisteredStep CustomApi(string uniqueName)
    {
        return new RegisteredStep(uniqueName, null, PluginStage.MainOperation, null);
    }

    /// <summary>A culture-independent description of a context, in the shape of <see cref="ToString"/>.</summary>
    /// <param name="context">The execution context.</param>
    /// <returns>For example <c>Update account PreOperation Synchronous</c>.</returns>
    public static string Describe(IPluginExecutionContext context)
    {
        Guard.NotNull(context);
        return Join(context.MessageName, context.PrimaryEntityName, ((PluginStage)context.Stage).ToString(), ((PluginMode)context.Mode).ToString());
    }

    /// <summary>True when message, table, stage and mode of the context are those of the step.</summary>
    /// <param name="context">The execution context.</param>
    /// <returns>True when the context belongs to this step; images are not looked at.</returns>
    public bool Matches(IPluginExecutionContext context)
    {
        Guard.NotNull(context);
        return string.Equals(context.MessageName, Message, StringComparison.Ordinal)
            && (Table is null || string.Equals(context.PrimaryEntityName, Table, StringComparison.Ordinal))
            && context.Stage == (int)Stage
            && (Mode is null || context.Mode == (int)Mode.Value);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Join(Message, Table ?? "*", Stage.ToString(), Mode?.ToString() ?? "*");
    }

    /// <summary>The first declared image the context does not carry, as an error; null when all are there.</summary>
    /// <param name="context">The execution context.</param>
    /// <returns>The error, or null.</returns>
    internal D365Error? MissingImage(IPluginExecutionContext context)
    {
        var pre = PreImages.FirstOrDefault(name => !Has(context.PreEntityImages, name));
        if (pre is not null)
        {
            return new D365Error(PluginTextKeys.Plugin.Expect.PreImage, new TranslationArgument("name", pre));
        }

        var post = PostImages.FirstOrDefault(name => !Has(context.PostEntityImages, name));
        return post is null ? null : new D365Error(PluginTextKeys.Plugin.Expect.PostImage, new TranslationArgument("name", post));
    }

    private static bool Has(EntityImageCollection images, string name)
    {
        return images.TryGetValue(name, out var image) && image is not null;
    }

    private static string Join(params string[] parts)
    {
        return string.Join(" ", parts.Where(part => !string.IsNullOrEmpty(part)));
    }
}
