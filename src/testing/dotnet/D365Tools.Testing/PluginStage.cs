// SPDX-License-Identifier: MIT

namespace D365Tools.Testing;

/// <summary>The pipeline stage a plug-in step runs in. The values are the platform's stage numbers.</summary>
public enum PluginStage
{
    /// <summary>Before the main operation, outside the database transaction.</summary>
    PreValidation = 10,

    /// <summary>Before the main operation, inside the database transaction.</summary>
    PreOperation = 20,

    /// <summary>After the main operation.</summary>
    PostOperation = 40,
}
