// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using D365Tools.Mcp.Configuration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Writes;

/// <summary>
/// Limits executed writes per session: at most <see cref="McpSettings.WriteRateLimit"/> within any sliding minute.
/// Previews do not count.
/// </summary>
internal sealed class WriteRateLimiter
{
    /// <summary>The window of the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly int _limit;
    private readonly TimeProvider _time;
    private readonly TranslationKey _error;
    private readonly Queue<DateTimeOffset> _writes = new();
    private readonly Lock _gate = new();

    public WriteRateLimiter(int limit, TimeProvider time)
        : this(limit, time, McpErrorKeys.WriteRateLimited)
    {
    }

    /// <summary>Creates a limiter that reports with another error key (the screenshot limit).</summary>
    public WriteRateLimiter(int limit, TimeProvider time, TranslationKey error)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        _limit = limit;
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _error = error;
    }

    /// <summary>Takes one write from the budget.</summary>
    /// <exception cref="D365Exception">The limiter's error key (<see cref="McpErrorKeys.WriteRateLimited"/> by default) with the seconds to wait.</exception>
    public void Acquire()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            while (_writes.Count > 0 && _writes.Peek() + Window <= now)
            {
                _writes.Dequeue();
            }

            if (_writes.Count >= _limit)
            {
                var wait = _writes.Peek() + Window - now;
                throw new D365Exception(_error, new TranslationArgument("seconds", (int)Math.Ceiling(wait.TotalSeconds)));
            }

            _writes.Enqueue(now);
        }
    }
}

/// <summary>
/// The write safeguards of one MCP session: its random id, the confirmation tokens (with a per-session random
/// key), the write rate limit and the environment label shown in previews.
/// </summary>
internal sealed class WriteSession
{
    public WriteSession(McpSettings settings, string environment, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Environment = environment ?? throw new ArgumentNullException(nameof(environment));
        Tokens = ConfirmationTokens.CreateRandom(time);
        RateLimiter = new WriteRateLimiter(settings.WriteRateLimit, time);
        Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    }

    /// <summary>Gets the random session id that tokens are bound to.</summary>
    public string Id { get; }

    /// <summary>Gets the environment label (host name of the environment URL).</summary>
    public string Environment { get; }

    /// <summary>Gets the confirmation tokens.</summary>
    public ConfirmationTokens Tokens { get; }

    /// <summary>Gets the write rate limiter.</summary>
    public WriteRateLimiter RateLimiter { get; }
}
