// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;

namespace D365Tools.Mcp.Tools;

/// <summary><c>whoami</c>: the signed-in user and the session's capabilities; one roundtrip. Offered by the data and the dev toolset.</summary>
internal sealed class WhoAmITool : IMcpTool
{
    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("whoami", Toolset.Data, isWrite: false, alsoIn: Toolset.Dev);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var response = await context.Reader.WhoAmIAsync(cancellationToken);
        var payload = new JsonObject
        {
            ["userId"] = response.UserId.ToString(),
            ["businessUnitId"] = response.BusinessUnitId.ToString(),
            ["organizationId"] = response.OrganizationId.ToString(),
            ["profile"] = context.ProfileName,
            ["environmentType"] = context.Capabilities.EnvironmentType.ToString().ToLowerInvariant(),
            ["canWrite"] = context.Capabilities.CanWrite,
        };
        return new ToolResult(payload);
    }
}
