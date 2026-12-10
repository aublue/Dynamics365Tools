// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Mcp.Http.Hosting;

namespace D365Tools.Mcp.Http;

/// <summary>Entry point of the hosted MCP server.</summary>
public static class Program
{
    /// <summary>Serves MCP over Streamable HTTP; see the README for the settings.</summary>
    /// <param name="args">The command-line arguments (MCP settings).</param>
    /// <returns>The process exit code.</returns>
    public static Task<int> Main(string[] args) =>
        HttpHost.RunAsync(args, new ProcessEnvironmentVariables(), Console.Out, Console.Error, CancellationToken.None);
}
