// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Connection.TokenCache;

/// <summary>Where and how the user token cache is persisted.</summary>
public sealed record TokenCacheOptions
{
    /// <summary>Gets the directory of the cache (lock file, and the cache itself when unencrypted).</summary>
    public required string CacheDirectory { get; init; }

    /// <summary>Gets the cache file name.</summary>
    public string CacheFileName { get; init; } = "msal-token-cache.bin";

    /// <summary>
    /// Gets a value indicating whether an unencrypted cache file may be used when no keyring is available.
    /// Off by default; turning it on stores refresh tokens in plain text and logs a warning.
    /// </summary>
    public bool AllowUnencryptedFallback { get; init; }
}
