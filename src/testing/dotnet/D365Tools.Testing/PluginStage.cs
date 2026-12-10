// SPDX-License-Identifier: MIT

namespace D365Tools.Testing;

/// <summary>The pipeline stage a plug-in step runs in. The values are the platform's stage numbers.</summary>
/// <remarks>
/// The plug-in runtime has an enum of the same name and values, compiled into every plug-in assembly, so this library
/// cannot reference it. Test files that import both namespaces use an alias:
/// <c>using TestStage = D365Tools.Testing.PluginStage;</c>.
/// </remarks>
public enum PluginStage
{
    /// <summary>Before the main operation, outside the database transaction.</summary>
    PreValidation = 10,

    /// <summary>Before the main operation, inside the database transaction.</summary>
    PreOperation = 20,

    /// <summary>The main operation; only the plug-in of a custom API runs here.</summary>
    MainOperation = 30,

    /// <summary>After the main operation.</summary>
    PostOperation = 40,
}
