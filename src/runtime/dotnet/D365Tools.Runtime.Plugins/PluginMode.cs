// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.Plugins;

/// <summary>Whether a plug-in step runs synchronously or asynchronously. The values are the platform's mode numbers.</summary>
public enum PluginMode
{
    /// <summary>The caller waits for the plug-in.</summary>
    Synchronous = 0,

    /// <summary>The plug-in runs later, in the background.</summary>
    Asynchronous = 1,
}
