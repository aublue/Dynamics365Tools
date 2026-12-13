// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Images;
using D365Tools.Browser.Routing;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using Microsoft.Playwright;

namespace D365Tools.Browser.Hosting;

/// <summary>Lifecycle limits of the shared browser.</summary>
/// <param name="IdleTimeout">The browser closes after this time without a capture.</param>
/// <param name="MemoryLimit">The browser restarts after a capture when its processes use more bytes than this.</param>
public sealed record BrowserLimits(TimeSpan IdleTimeout, long MemoryLimit)
{
    /// <summary>Gets the defaults: five minutes idle, 1.5 GB.</summary>
    public static BrowserLimits Default { get; } = new(TimeSpan.FromMinutes(5), 1536L * 1024 * 1024);
}

/// <summary>
/// The one browser of a server process. It starts lazily on the first capture, serves one capture at a time, closes
/// after the idle timeout and restarts when its processes grow beyond the memory limit (measured on Linux). A failed
/// capture that is not a known error closes the browser, so the next capture starts a fresh one.
/// </summary>
public sealed class SharedBrowser : IScreenshotBrowser
{
    private readonly Uri _environment;
    private readonly Func<CancellationToken, Task<BrowserSession>> _start;
    private readonly BrowserLimits _limits;
    private readonly IProcessMemory _memory;
    private readonly PageCapturer _capturer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ITimer _idle;
    private readonly TimeProvider _time;
    private long _lastUse;
    private BrowserSession? _session;

    internal SharedBrowser(
        Uri environment,
        Func<CancellationToken, Task<BrowserSession>> start,
        BrowserLimits limits,
        IProcessMemory memory,
        PageCapturer capturer,
        TimeProvider time)
    {
        _environment = environment;
        _start = start;
        _limits = limits;
        _memory = memory;
        _capturer = capturer;
        _time = time;
        _idle = time.CreateTimer(_ => _ = CloseIdleAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Gets a value indicating whether the browser is running.</summary>
    public bool IsRunning => Volatile.Read(ref _session) is not null;

    /// <summary>Creates the browser of a profile; nothing starts until the first capture.</summary>
    /// <param name="profile">The connection profile (Windows authentication).</param>
    /// <param name="secrets">Resolves the password reference.</param>
    /// <param name="hostAddress">The address of the environment host for labs without DNS, or null.</param>
    /// <param name="limits">The lifecycle limits.</param>
    /// <param name="environment">The environment variables (Node.js of the driver).</param>
    /// <returns>The browser.</returns>
    public static SharedBrowser Create(
        ConnectionProfile profile,
        ISecretResolver secrets,
        IPAddress? hostAddress,
        BrowserLimits limits,
        IEnvironmentVariables environment)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var setup = new DriverSetup(environment);
        var url = Normalize(profile.EnvironmentUrl);
        async Task<BrowserSession> StartAsync(CancellationToken cancellationToken)
        {
            setup.Configure();
            var client = await EnvironmentClient.CreateAsync(profile, secrets, hostAddress, cancellationToken);
            return await BrowserSession.StartAsync(await Playwright.CreateAsync(), url, client);
        }

        return new SharedBrowser(url, StartAsync, limits, ProcessTreeMemory.System, PageCapturer.Default, TimeProvider.System);
    }

    /// <inheritdoc/>
    public async Task<CaptureResult> CaptureAsync(CaptureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = PagePlan.Create(request.Target);
        await _gate.WaitAsync(cancellationToken);
        _idle.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        try
        {
            var session = _session ??= await _start(cancellationToken);
            var result = await CaptureAsync(session, plan, request, cancellationToken);
            await EnforceMemoryAsync();
            return result;
        }
        catch (Exception exception) when (exception is not D365Exception and not OperationCanceledException)
        {
            await CloseAsync();
            throw;
        }
        finally
        {
            _lastUse = _time.GetTimestamp();
            _idle.Change(_limits.IdleTimeout, Timeout.InfiniteTimeSpan);
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await _idle.DisposeAsync();
            await CloseAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    internal static Uri Normalize(Uri environment) =>
        environment.AbsolutePath.EndsWith('/') ? environment : new Uri(environment.AbsoluteUri + "/");

    private async Task<CaptureResult> CaptureAsync(BrowserSession session, PagePlan plan, CaptureRequest request, CancellationToken cancellationToken)
    {
        var language = request.Language is { } lcid
            ? await UserLanguage.SwitchAsync(session.Client, _environment, lcid, cancellationToken)
            : null;
        var page = await session.Context.NewPageAsync();
        try
        {
            var (png, stable, masked) = await _capturer.CaptureAsync(page, _environment, plan, request, cancellationToken);
            var (width, height) = PngImage.Size(png);
            var (preview, previewWidth, previewHeight) = await ImageFit.FitAsync(session.Context, png, request.PreviewBytes);
            return new CaptureResult(png, width, height, preview, previewWidth, previewHeight, plan.RelativeUrl, stable, masked);
        }
        finally
        {
            await page.CloseAsync();
            if (language is not null)
            {
                await language.DisposeAsync();
            }
        }
    }

    private async Task EnforceMemoryAsync()
    {
        if (_memory.DescendantBytes(Environment.ProcessId) > _limits.MemoryLimit)
        {
            await CloseAsync();
        }
    }

    private async Task CloseIdleAsync()
    {
        await _gate.WaitAsync();
        try
        {
            // A capture that started after the timer fired has used the browser since; it re-armed the timer.
            if (_time.GetElapsedTime(_lastUse) >= _limits.IdleTimeout)
            {
                await CloseAsync();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task CloseAsync()
    {
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            await session.DisposeAsync();
        }
    }
}
