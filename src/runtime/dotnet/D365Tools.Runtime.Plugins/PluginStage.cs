// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.Plugins;

/// <summary>The pipeline stage of a plug-in step. The values are the platform's stage numbers.</summary>
public enum PluginStage
{
    /// <summary>Before the main operation, outside the database transaction.</summary>
    PreValidation = 10,

    /// <summary>Before the main operation, inside the database transaction.</summary>
    PreOperation = 20,

    /// <summary>The main operation; only custom API plug-ins run here.</summary>
    MainOperation = 30,

    /// <summary>After the main operation.</summary>
    PostOperation = 40,
}
