// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using Microsoft.Playwright;

namespace D365Tools.Browser.Capture;

/// <summary>Counts the requests of a page that are still running and remembers when the count last changed.</summary>
internal sealed class NetworkTracker
{
    private readonly TimeProvider _time;
    private int _running;
    private long _changed;

    public NetworkTracker(TimeProvider time)
    {
        _time = time;
        _changed = time.GetTimestamp();
    }

    /// <summary>Gets the number of running requests.</summary>
    public int Running => Volatile.Read(ref _running);

    /// <summary>Starts counting the requests of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The tracker.</returns>
    public static NetworkTracker Attach(IPage page, TimeProvider time)
    {
        var tracker = new NetworkTracker(time);
        page.Request += (_, _) => tracker.Started();
        page.RequestFinished += (_, _) => tracker.Ended();
        page.RequestFailed += (_, _) => tracker.Ended();
        return tracker;
    }

    /// <summary>Returns whether no request has run for the given time.</summary>
    /// <param name="quiet">The time without requests.</param>
    /// <returns><see langword="true"/> when the network is quiet.</returns>
    public bool IsQuiet(TimeSpan quiet) => Running <= 0 && _time.GetElapsedTime(Interlocked.Read(ref _changed)) >= quiet;

    public void Started()
    {
        // Quiet needs no running request, so only the end of a request restarts the quiet time.
        Interlocked.Increment(ref _running);
    }

    public void Ended()
    {
        Interlocked.Decrement(ref _running);
        Interlocked.Exchange(ref _changed, _time.GetTimestamp());
    }
}
