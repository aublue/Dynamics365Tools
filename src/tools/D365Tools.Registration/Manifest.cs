// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;

namespace D365Tools.Registration;

/// <summary>The registration manifest of one plug-in assembly (schema <c>schemas/plugin-registration.schema.json</c>).</summary>
/// <param name="FormatVersion">The manifest format version.</param>
/// <param name="Assembly">The assembly.</param>
/// <param name="PluginTypes">The plug-in types with steps or a custom API, ordered by type name.</param>
/// <param name="CustomApis">The custom APIs, ordered by unique name.</param>
public sealed record PluginManifest(
    int FormatVersion,
    AssemblyEntry Assembly,
    IReadOnlyList<PluginTypeEntry> PluginTypes,
    IReadOnlyList<CustomApiEntry> CustomApis)
{
    /// <summary>The current format version.</summary>
    public const int CurrentFormatVersion = 1;
}

/// <summary>The plug-in assembly.</summary>
/// <param name="Id">The deterministic id.</param>
/// <param name="Name">The simple assembly name.</param>
/// <param name="Version">The assembly version, which stays fixed between releases.</param>
/// <param name="Culture">The culture, <c>neutral</c> for none.</param>
/// <param name="PublicKeyToken">The public key token in lower-case hex; <see langword="null"/> when unsigned.</param>
public sealed record AssemblyEntry(Guid Id, string Name, string Version, string Culture, string? PublicKeyToken);

/// <summary>A plug-in type.</summary>
/// <param name="Id">The deterministic id.</param>
/// <param name="TypeName">The full type name.</param>
/// <param name="Steps">The steps, ordered by message, table and stage.</param>
public sealed record PluginTypeEntry(Guid Id, string TypeName, IReadOnlyList<StepEntry> Steps);

/// <summary>A step.</summary>
/// <param name="Id">The deterministic id from assembly, type, message, table and stage.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Message">The message.</param>
/// <param name="Table">The table; <see langword="null"/> for a message-only step.</param>
/// <param name="Stage">The stage: <c>preValidation</c>, <c>preOperation</c>, <c>mainOperation</c> or <c>postOperation</c>.</param>
/// <param name="Mode">The mode: <c>synchronous</c> or <c>asynchronous</c>.</param>
/// <param name="ExecutionOrder">The execution order (rank).</param>
/// <param name="FilteringAttributes">The filtering attributes, sorted; <see langword="null"/> for none.</param>
/// <param name="AsyncAutoDelete">Whether successful asynchronous jobs are deleted.</param>
/// <param name="RunAs">The user: <c>callingUser</c>, <c>system</c> or <c>user</c>.</param>
/// <param name="RunAsUserKey">The key of the user for <c>user</c>, resolved per environment.</param>
/// <param name="ConfigurationKey">The key of the unsecure configuration, resolved per environment.</param>
/// <param name="Images">The images, ordered by name.</param>
public sealed record StepEntry(
    Guid Id,
    string Name,
    string? Description,
    string Message,
    string? Table,
    string Stage,
    string Mode,
    int ExecutionOrder,
    IReadOnlyList<string>? FilteringAttributes,
    bool AsyncAutoDelete,
    string RunAs,
    string? RunAsUserKey,
    string? ConfigurationKey,
    IReadOnlyList<ImageEntry> Images);

/// <summary>An entity image of a step.</summary>
/// <param name="Id">The deterministic id from step and image name.</param>
/// <param name="Name">The name.</param>
/// <param name="EntityAlias">The alias the plug-in reads the image with; the same as the name.</param>
/// <param name="Type">The type: <c>pre</c>, <c>post</c> or <c>both</c>.</param>
/// <param name="MessagePropertyName">The message property the image is taken from.</param>
/// <param name="Attributes">The columns, sorted.</param>
public sealed record ImageEntry(Guid Id, string Name, string EntityAlias, string Type, string MessagePropertyName, IReadOnlyList<string> Attributes);

/// <summary>A custom API.</summary>
/// <param name="Id">The deterministic id from the unique name.</param>
/// <param name="UniqueName">The unique name.</param>
/// <param name="PluginTypeId">The id of the implementing plug-in type.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The description.</param>
/// <param name="BindingType">The binding: <c>global</c>, <c>entity</c> or <c>entityCollection</c>.</param>
/// <param name="BoundTable">The bound table.</param>
/// <param name="IsFunction">Whether the API is a function.</param>
/// <param name="IsPrivate">Whether the API is private.</param>
/// <param name="AllowedStepType">The allowed custom steps: <c>none</c>, <c>asyncOnly</c> or <c>syncAndAsync</c>.</param>
/// <param name="ExecutePrivilegeName">The privilege a caller needs.</param>
/// <param name="RequestParameters">The request parameters, ordered by name.</param>
/// <param name="ResponseProperties">The response properties, ordered by name.</param>
public sealed record CustomApiEntry(
    Guid Id,
    string UniqueName,
    Guid PluginTypeId,
    string? DisplayName,
    string? Description,
    string BindingType,
    string? BoundTable,
    bool IsFunction,
    bool IsPrivate,
    string AllowedStepType,
    string? ExecutePrivilegeName,
    IReadOnlyList<CustomApiFieldEntry> RequestParameters,
    IReadOnlyList<CustomApiFieldEntry> ResponseProperties);

/// <summary>A request parameter or response property of a custom API.</summary>
/// <param name="Id">The deterministic id from API, direction and name.</param>
/// <param name="UniqueName">The unique name.</param>
/// <param name="Type">The type, for example <c>string</c> or <c>entityReference</c>.</param>
/// <param name="IsOptional">Whether a request parameter is optional; <see langword="null"/> for response properties.</param>
/// <param name="Table">The table of row and row-reference values.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The description.</param>
public sealed record CustomApiFieldEntry(Guid Id, string UniqueName, string Type, bool? IsOptional, string? Table, string? DisplayName, string? Description);
