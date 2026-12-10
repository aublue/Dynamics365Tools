// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;

namespace D365Tools.Mcp.Metadata;

/// <summary>Chooses the metadata source and cache from the settings.</summary>
internal static class MetadataSetup
{
    /// <summary>
    /// Creates the cache: the snapshot folder when one is configured, otherwise live metadata, which is also kept on
    /// disk when the disk cache is switched on and a cache directory is known.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="profile">The connection profile (its name and environment key the disk cache).</param>
    /// <param name="cacheDirectory">The cache directory, or null.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The cache.</returns>
    public static MetadataCache Create(McpSettings settings, ConnectionProfile profile, string? cacheDirectory, TimeProvider time)
    {
        var ttl = TimeSpan.FromSeconds(settings.MetadataTtl);
        if (settings.MetadataSnapshot is { } folder)
        {
            return new MetadataCache(new SnapshotMetadataSource(folder), ttl, time);
        }

        var disk = settings.MetadataDiskCache && cacheDirectory is not null
            ? new MetadataDiskStore(cacheDirectory, profile.Name, profile.EnvironmentUrl)
            : null;
        return new MetadataCache(new LiveMetadataSource(), ttl, time, disk);
    }
}
