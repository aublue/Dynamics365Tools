// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Browser.Capture;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Writes;

namespace D365Tools.Mcp.Screenshots;

/// <summary>What the screenshot tool needs beyond a read call: the browser, its rate limit, the profile and a clock.</summary>
internal sealed class ScreenshotAccess
{
    public ScreenshotAccess(IScreenshotBrowser browser, ConnectionProfile profile, McpSettings settings, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Browser = browser ?? throw new ArgumentNullException(nameof(browser));
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        Time = time ?? throw new ArgumentNullException(nameof(time));
        Limiter = new WriteRateLimiter(settings.ScreenshotRateLimit, time, McpErrorKeys.ScreenshotRateLimited);
        Store = settings.ProjectRoot is { } root ? new ScreenshotStore(root) : null;
    }

    /// <summary>Gets the browser of the process.</summary>
    public IScreenshotBrowser Browser { get; }

    /// <summary>Gets the connection profile (environment URL, name and type; never a secret).</summary>
    public ConnectionProfile Profile { get; }

    /// <summary>Gets the clock of the metadata timestamps.</summary>
    public TimeProvider Time { get; }

    /// <summary>Gets the screenshot rate limit of the session.</summary>
    public WriteRateLimiter Limiter { get; }

    /// <summary>Gets the store of the project root, or null when saving is not configured.</summary>
    public ScreenshotStore? Store { get; }
}
