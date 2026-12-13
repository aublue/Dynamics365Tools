// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Routing;
using D365Tools.Connection.Platform;

namespace D365Tools.Browser.Tests.TestSupport;

/// <summary>Answers HTTP requests with a function and records them (with their bodies).</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _answer = answer;
    }

    public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

    public static EnvironmentClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer, out FakeHandler handler, IPAddress? address = null)
    {
        handler = new FakeHandler(answer);
        return new EnvironmentClient(new HttpClient(handler), address);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        return _answer(request);
    }
}

/// <summary>Environment variables from a dictionary.</summary>
internal sealed class Variables : IEnvironmentVariables
{
    private readonly Dictionary<string, string> _values;

    public Variables(params (string Name, string Value)[] values)
    {
        _values = values.ToDictionary(value => value.Name, value => value.Value);
    }

    public string? Read(string name) => _values.GetValueOrDefault(name);
}

/// <summary>A clock whose time and timers only move when the test says so.</summary>
internal sealed class ManualTime : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public IReadOnlyList<ManualTimer> Timers => _timers;

    public override long GetTimestamp() => _ticks;

    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(_ticks);

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, dueTime);
        _timers.Add(timer);
        return timer;
    }
}

/// <summary>A timer that fires when the test calls <see cref="Fire"/>.</summary>
internal sealed class ManualTimer : ITimer
{
    private readonly TimerCallback _callback;
    private readonly object? _state;

    public ManualTimer(TimerCallback callback, object? state, TimeSpan dueTime)
    {
        _callback = callback;
        _state = state;
        DueTime = dueTime;
    }

    public TimeSpan DueTime { get; private set; }

    public bool Disposed { get; private set; }

    public bool Change(TimeSpan dueTime, TimeSpan period)
    {
        DueTime = dueTime;
        return true;
    }

    public void Fire() => _callback(_state);

    public void Dispose() => Disposed = true;

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>A folder that is deleted at the end of the test.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = Directory.CreateTempSubdirectory("d365tools-browser-").FullName;
    }

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

/// <summary>PNG images for tests.</summary>
internal static class Png
{
    /// <summary>A PNG header of the given size followed by padding; enough for size checks.</summary>
    public static byte[] Of(int width, int height, int padding = 0)
    {
        var bytes = new byte[24 + padding];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(bytes, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }
}

/// <summary>Reads error arguments by name.</summary>
internal static class ErrorArguments
{
    public static object? Arg(this Runtime.Errors.D365Exception exception, string name) =>
        exception.Error.Arguments.TryGetValue(name, out var value) ? value : throw new KeyNotFoundException(name);
}

/// <summary>A clock that jumps forward by the due time of every timer and fires it, so delays take no real time.</summary>
internal sealed class JumpingTime : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, dueTime);
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            Advance(dueTime);
            ThreadPool.QueueUserWorkItem(_ => callback(state));
        }

        return timer;
    }
}
