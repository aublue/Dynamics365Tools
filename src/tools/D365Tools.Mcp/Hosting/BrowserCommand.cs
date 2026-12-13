// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using D365Tools.Browser.Hosting;
using D365Tools.Mcp.Errors;
using D365Tools.Runtime.Errors;

namespace D365Tools.Mcp.Hosting;

/// <summary>
/// <c>d365tools-mcp browser install</c>: installs the Firefox build that the screenshot tool's Playwright version
/// pins. The server never downloads a browser on its own; this command is the one explicit step.
/// </summary>
internal static class BrowserCommand
{
    /// <summary>Returns whether the arguments are the install command.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns><see langword="true"/> for exactly <c>browser install</c>.</returns>
    public static bool Matches(IReadOnlyList<string> args) =>
        args is ["browser", "install"];

    /// <summary>Installs Firefox; the driver prints its progress to standard output.</summary>
    /// <param name="setup">The driver setup.</param>
    /// <param name="error">Receives the error message.</param>
    /// <returns>The exit code.</returns>
    public static int Install(DriverSetup setup, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            setup.InstallFirefox();
            return McpHost.ExitOk;
        }
        catch (D365Exception exception)
        {
            error.WriteLine(EnglishMessages.Default.Format(exception.Error));
            return McpHost.ExitStartupFailed;
        }
    }
}
