// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Mcp.Hosting;

namespace D365Tools.Mcp.Host;

/// <summary>Entry point of the stdio MCP server.</summary>
public static class Program
{
    /// <summary>Serves MCP over standard input and output; logs and audit entries go to standard error.</summary>
    /// <param name="args">The command-line arguments; see the README for the options.</param>
    /// <returns>The process exit code.</returns>
    public static Task<int> Main(string[] args) =>
        McpHost.RunStdioAsync(
            args,
            new ProcessEnvironmentVariables(),
            Console.Error,
            Console.OpenStandardInput(),
            Console.OpenStandardOutput(),
            CancellationToken.None);
}
