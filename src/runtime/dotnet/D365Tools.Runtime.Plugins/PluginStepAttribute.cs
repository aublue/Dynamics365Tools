// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Declares one registration step of a plug-in class. The attribute is the only source of the registration: the
/// <c>dvt plugin manifest</c> command reads it from the compiled assembly and writes the registration manifest. The
/// runtime never reads it. Use the generated constants for table and column names.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class PluginStepAttribute : Attribute
{
    /// <summary>Declares a step for a message on a table.</summary>
    /// <param name="message">The message, for example <see cref="PluginMessage.Update"/>.</param>
    /// <param name="table">The logical name of the table, from the generated early-bound class.</param>
    /// <param name="stage">The pipeline stage.</param>
    /// <param name="mode">Synchronous or asynchronous; asynchronous steps run after the main operation only.</param>
    public PluginStepAttribute(string message, string table, PluginStage stage, PluginMode mode = PluginMode.Synchronous)
    {
        Message = message;
        Table = table;
        Stage = stage;
        Mode = mode;
    }

    /// <summary>Declares a step for a message that is not bound to a table, for example a custom API.</summary>
    /// <param name="message">The message, for example the unique name of a custom API.</param>
    /// <param name="stage">The pipeline stage.</param>
    /// <param name="mode">Synchronous or asynchronous; asynchronous steps run after the main operation only.</param>
    public PluginStepAttribute(string message, PluginStage stage, PluginMode mode = PluginMode.Synchronous)
    {
        Message = message;
        Stage = stage;
        Mode = mode;
    }

    /// <summary>Gets the message.</summary>
    public string Message { get; }

    /// <summary>Gets the logical name of the table; <see langword="null"/> for a message-only step.</summary>
    public string? Table { get; }

    /// <summary>Gets the pipeline stage.</summary>
    public PluginStage Stage { get; }

    /// <summary>Gets the execution mode.</summary>
    public PluginMode Mode { get; }

    /// <summary>Gets or sets the execution order (rank) among the steps of the same message and stage. Default 1.</summary>
    public int ExecutionOrder { get; set; } = 1;

    /// <summary>
    /// Gets or sets the columns whose change triggers an <see cref="PluginMessage.Update"/> step, from the generated
    /// <c>Fields</c> constants. Without filtering attributes every update triggers the step.
    /// </summary>
    public string[]? FilteringAttributes { get; set; }

    /// <summary>Gets or sets the step name; without a name the manifest derives one from type, message and table.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the description of the step.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets a value indicating whether successful asynchronous jobs are deleted. Asynchronous steps only.</summary>
    public bool AsyncAutoDelete { get; set; }

    /// <summary>Gets or sets the user the step runs as. Default: the calling user.</summary>
    public PluginRunAs RunAs { get; set; } = PluginRunAs.CallingUser;

    /// <summary>
    /// Gets or sets the key of the user for <see cref="PluginRunAs.User"/>. The key is resolved to a user per
    /// environment at registration time; user ids never appear in code.
    /// </summary>
    public string? RunAsUserKey { get; set; }

    /// <summary>
    /// Gets or sets the key of the unsecure configuration. The value is resolved per environment at registration
    /// time; configuration values never appear in code.
    /// </summary>
    public string? ConfigurationKey { get; set; }
}
