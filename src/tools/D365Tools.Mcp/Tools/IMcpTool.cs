// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Writes;
using ModelContextProtocol.Protocol;

namespace D365Tools.Mcp.Tools;

/// <summary>What the safeguards need to know about a tool before it is offered.</summary>
/// <param name="Toolset">The toolset it belongs to.</param>
/// <param name="IsWrite">The tool changes data.</param>
/// <param name="Definition">The protocol definition (name, description, input schema, annotations).</param>
/// <param name="AlsoIn">A second toolset that offers the same tool, if any.</param>
internal sealed record ToolDescriptor(Toolset Toolset, bool IsWrite, Tool Definition, Toolset? AlsoIn = null)
{
    /// <summary>Gets a value indicating whether the tool changes customizations and may only run against Dev profiles.</summary>
    public bool DevOnly { get; init; }

    /// <summary>Gets the tool name.</summary>
    public string Name => Definition.Name;

    /// <summary>Loads a definition from the embedded <c>Tools/Definitions/&lt;name&gt;.json</c>.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="toolset">The toolset.</param>
    /// <param name="isWrite">The tool changes data.</param>
    /// <param name="alsoIn">A second toolset that offers the same tool, if any.</param>
    /// <returns>The descriptor.</returns>
    public static ToolDescriptor Load(string name, Toolset toolset, bool isWrite, Toolset? alsoIn = null)
    {
        var resource = "D365Tools.Mcp.Tools.Definitions." + name + ".json";
        using var stream = typeof(ToolDescriptor).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException(resource);
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        var definition = new Tool
        {
            Name = root.GetProperty("name").GetString()!,
            Title = root.GetProperty("title").GetString(),
            Description = root.GetProperty("description").GetString(),
            InputSchema = root.GetProperty("inputSchema").Clone(),
            Annotations = new ToolAnnotations
            {
                Title = root.GetProperty("title").GetString(),
                ReadOnlyHint = !isWrite,
                DestructiveHint = isWrite,
                IdempotentHint = !isWrite,
                OpenWorldHint = false,
            },
        };
        return new ToolDescriptor(toolset, isWrite, definition, alsoIn);
    }
}

/// <summary>The outcome of a successful call, plus what the audit log records about it (never record values).</summary>
/// <param name="Payload">The response.</param>
/// <param name="Table">The table that was read, if any.</param>
/// <param name="Rows">The number of records returned, if any.</param>
/// <param name="Truncated">The response budget or the text limit shortened the response.</param>
internal sealed record ToolResult(JsonObject Payload, string? Table = null, int? Rows = null, bool Truncated = false)
{
    /// <summary>Gets a PNG image sent after the JSON payload, if any.</summary>
    public byte[]? Image { get; init; }
}

/// <summary>Everything a tool call may use.</summary>
/// <param name="Reader">The Dataverse read operations.</param>
/// <param name="Settings">The server settings.</param>
/// <param name="ProfileName">The connection profile name.</param>
/// <param name="Capabilities">What the session may do.</param>
/// <param name="Formatter">The record formatter.</param>
/// <param name="Metadata">The metadata cache of the connection.</param>
/// <param name="Write">The write operations and safeguards; only write tools get them.</param>
internal sealed record ToolContext(
    IDataverseReader Reader,
    McpSettings Settings,
    string ProfileName,
    ConnectionCapabilities Capabilities,
    RecordFormatter Formatter,
    MetadataCache Metadata,
    WriteAccess? Write = null)
{
    /// <summary>Gets the browser and limits of the screenshot tool (null when no browser is configured); only that tool uses them.</summary>
    public Screenshots.ScreenshotAccess? Screenshots { get; init; }
}

/// <summary>A tool. It reads its arguments, calls Dataverse through the context and shapes the response.</summary>
internal interface IMcpTool
{
    /// <summary>Gets the descriptor.</summary>
    ToolDescriptor Descriptor { get; }

    /// <summary>Runs the tool.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="context">The call context.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The result.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">An argument or safeguard violation.</exception>
    Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken);
}
