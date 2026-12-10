// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Declares an entity image of the steps of a plug-in class. Without <see cref="Step"/> the image belongs to every
/// step of the class; with it, only to the step of that name. The runtime never reads the attribute.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class PluginImageAttribute : Attribute
{
    /// <summary>Declares an image.</summary>
    /// <param name="name">The image name and alias, usually <see cref="PluginImages.PreImage"/> or <see cref="PluginImages.PostImage"/>.</param>
    /// <param name="type">Pre-image, post-image or both.</param>
    /// <param name="attributes">The columns of the image, from the generated <c>Fields</c> constants.</param>
    public PluginImageAttribute(string name, PluginImageType type, params string[] attributes)
    {
        Name = name;
        Type = type;
        Attributes = attributes;
    }

    /// <summary>Gets the image name, which is also its alias.</summary>
    public string Name { get; }

    /// <summary>Gets the image type.</summary>
    public PluginImageType Type { get; }

    /// <summary>Gets the columns of the image.</summary>
    public string[] Attributes { get; }

    /// <summary>Gets or sets the name of the step the image belongs to; <see langword="null"/> for every step of the class.</summary>
    public string? Step { get; set; }
}
