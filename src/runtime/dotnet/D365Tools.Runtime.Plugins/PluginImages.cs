// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// The project-wide default names of entity images. The accessors without an image name use them, so register the
/// default pre-image and post-image of a step under these names.
/// </summary>
public static class PluginImages
{
    /// <summary>The default name of the pre-image.</summary>
    public const string PreImage = "PreImage";

    /// <summary>The default name of the post-image.</summary>
    public const string PostImage = "PostImage";
}
