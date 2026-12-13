// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Platform;

namespace D365Tools.Connection.TokenCache;

/// <summary>Where and how the user token cache is persisted.</summary>
public sealed record TokenCacheOptions
{
    /// <summary>
    /// The environment variable that allows the unencrypted fallback when it is <c>1</c> or <c>true</c>; meant for
    /// keyring-less environments such as dev containers. Any other value keeps the fallback off.
    /// </summary>
    public const string AllowUnencryptedVariable = "DVT_TOKEN_CACHE_UNENCRYPTED";

    /// <summary>Gets the directory of the cache (lock file, and the cache itself when unencrypted).</summary>
    public required string CacheDirectory { get; init; }

    /// <summary>Gets the cache file name.</summary>
    public string CacheFileName { get; init; } = "msal-token-cache.bin";

    /// <summary>
    /// Gets a value indicating whether an unencrypted cache file may be used when no keyring is available.
    /// Off by default; turning it on stores refresh tokens in plain text and logs a warning.
    /// </summary>
    public bool AllowUnencryptedFallback { get; init; }

    /// <summary>
    /// The options of the local tools: the cache in the XDG cache directory, the unencrypted fallback only when
    /// <see cref="AllowUnencryptedVariable"/> is <c>1</c> or <c>true</c>.
    /// </summary>
    /// <param name="paths">Resolves the cache directory.</param>
    /// <param name="environment">The environment variables.</param>
    /// <returns>The options.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">Neither the XDG variable nor HOME is set.</exception>
    public static TokenCacheOptions FromEnvironment(ConfigurationPaths paths, IEnvironmentVariables environment)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(environment);
        var allow = environment.Read(AllowUnencryptedVariable);
        return new TokenCacheOptions
        {
            CacheDirectory = paths.CacheDirectory(),
            AllowUnencryptedFallback = allow == "1" || string.Equals(allow, "true", StringComparison.OrdinalIgnoreCase),
        };
    }
}
