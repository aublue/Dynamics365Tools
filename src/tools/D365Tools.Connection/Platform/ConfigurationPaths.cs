// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Platform;

/// <summary>
/// Default file locations following the XDG base directory specification:
/// profiles under <c>$XDG_CONFIG_HOME/d365tools</c> (default <c>~/.config/d365tools</c>),
/// the token cache under <c>$XDG_CACHE_HOME/d365tools</c> (default <c>~/.cache/d365tools</c>).
/// </summary>
public sealed class ConfigurationPaths
{
    /// <summary>The folder name below the XDG base directories.</summary>
    public const string ApplicationFolder = "d365tools";

    /// <summary>The file name of the profile store.</summary>
    public const string ProfileFileName = "profiles.json";

    private const string Home = "HOME";

    private readonly IEnvironmentVariables _environment;

    /// <summary>Creates the path resolver.</summary>
    /// <param name="environment">The environment variables.</param>
    public ConfigurationPaths(IEnvironmentVariables environment)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    /// <summary>Gets the default path of the profile file.</summary>
    /// <returns>The absolute file path.</returns>
    /// <exception cref="D365Exception">Neither the XDG variable nor HOME is set.</exception>
    public string ProfileFile() => Path.Combine(BaseDirectory("XDG_CONFIG_HOME", ".config"), ApplicationFolder, ProfileFileName);

    /// <summary>Gets the default directory of the token cache.</summary>
    /// <returns>The absolute directory path.</returns>
    /// <exception cref="D365Exception">Neither the XDG variable nor HOME is set.</exception>
    public string CacheDirectory() => Path.Combine(BaseDirectory("XDG_CACHE_HOME", ".cache"), ApplicationFolder);

    // The XDG specification ignores relative values.
    private string BaseDirectory(string variable, string homeFallback)
    {
        var xdg = _environment.Read(variable);
        if (xdg is not null && Path.IsPathFullyQualified(xdg))
        {
            return xdg;
        }

        var home = _environment.Read(Home)
            ?? throw new D365Exception(ConnectionErrorKeys.HomeDirectoryUnknown, new TranslationArgument("variable", Home));
        return Path.Combine(home, homeFallback);
    }
}
