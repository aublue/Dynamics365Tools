// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Connection.Platform;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Browser.Hosting;

/// <summary>
/// Prepares the Playwright driver and installs Firefox. The tools ship the driver's JavaScript package but no Node.js
/// binaries; the driver runs on the Node.js of the machine (the one the project template needs anyway), found through
/// <c>DVT_BROWSER_NODE</c>, Playwright's own <c>PLAYWRIGHT_NODEJS_PATH</c> or the <c>PATH</c>. Firefox is installed only
/// by an explicit command, never on demand: Playwright downloads the build pinned by its version into its browser
/// cache (<c>PLAYWRIGHT_BROWSERS_PATH</c>, by default <c>~/.cache/ms-playwright</c>).
/// </summary>
public sealed class DriverSetup
{
    /// <summary>The variable that names the Node.js executable for the driver.</summary>
    public const string NodeVariable = "DVT_BROWSER_NODE";

    /// <summary>Playwright's variable for the Node.js executable.</summary>
    public const string PlaywrightNodeVariable = "PLAYWRIGHT_NODEJS_PATH";

    /// <summary>The command that installs the browser.</summary>
    public const string InstallCommand = "d365tools-mcp browser install";

    private static readonly string[] NodeNames = ["node", "node.exe"];

    private readonly IEnvironmentVariables _environment;
    private readonly Action<string, string> _setVariable;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string[], int> _playwright;

    /// <summary>Creates the setup for the current process.</summary>
    /// <param name="environment">The environment variables.</param>
    public DriverSetup(IEnvironmentVariables environment)
        : this(environment, Environment.SetEnvironmentVariable, File.Exists, Microsoft.Playwright.Program.Main)
    {
    }

    internal DriverSetup(IEnvironmentVariables environment, Action<string, string> setVariable, Func<string, bool> fileExists, Func<string[], int> playwright)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _setVariable = setVariable;
        _fileExists = fileExists;
        _playwright = playwright;
    }

    /// <summary>Points the driver to Node.js.</summary>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.NodeMissing"/>.</exception>
    public void Configure()
    {
        var node = _environment.Read(NodeVariable) ?? _environment.Read(PlaywrightNodeVariable) ?? FindOnPath();
        if (node is null || !_fileExists(node))
        {
            throw new D365Exception(BrowserErrorKeys.NodeMissing, new TranslationArgument("variable", NodeVariable));
        }

        _setVariable(PlaywrightNodeVariable, node);
    }

    /// <summary>Installs the Firefox build of the Playwright version (a no-op when it is already installed).</summary>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.InstallFailed"/> or <see cref="BrowserErrorKeys.NodeMissing"/>.</exception>
    public void InstallFirefox()
    {
        Configure();
        var code = _playwright(["install", "firefox"]);
        if (code != 0)
        {
            throw new D365Exception(BrowserErrorKeys.InstallFailed, new TranslationArgument("code", code));
        }
    }

    private string? FindOnPath()
    {
        return _environment.Read("PATH")?
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(folder => NodeNames.Select(name => Path.Combine(folder, name)))
            .FirstOrDefault(_fileExists);
    }
}
