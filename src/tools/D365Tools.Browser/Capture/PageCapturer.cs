// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Playwright;

namespace D365Tools.Browser.Capture;

/// <summary>
/// Takes one screenshot on a new page: opens the planned URL, waits for the ready element, selects the tab, waits until
/// the page is stable (no running requests and no visible progress indicator for a moment), marks the masked elements
/// and captures the element or the page. Animations are stopped, masked elements are painted black and the notification
/// banner is hidden while the image is taken.
/// </summary>
internal sealed class PageCapturer
{
    /// <summary>Script that tells whether a progress indicator is visible.</summary>
    public const string ProgressScript =
        "() => Array.from(document.querySelectorAll(\"[role='progressbar'], [aria-busy='true']\")).some((element) => element.getBoundingClientRect().width > 0)";

    private readonly TimeProvider _time;
    private readonly TimeSpan _quiet;
    private readonly TimeSpan _poll;

    public PageCapturer(TimeProvider time, TimeSpan quiet, TimeSpan poll)
    {
        _time = time;
        _quiet = quiet;
        _poll = poll;
    }

    /// <summary>Gets the capturer with the production timing: half a second of quiet, polled every 100 milliseconds.</summary>
    public static PageCapturer Default { get; } = new(TimeProvider.System, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(100));

    /// <summary>Takes the screenshot.</summary>
    /// <param name="page">A new page of the browser context; the caller closes it.</param>
    /// <param name="environment">The environment URL (ends with a slash).</param>
    /// <param name="plan">The page plan.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    /// <returns>The image, whether the page was stable, and the number of masked elements.</returns>
    /// <exception cref="D365Exception">Timeout, navigation or element errors.</exception>
    public async Task<(byte[] Png, bool Stable, int Masked)> CaptureAsync(
        IPage page,
        Uri environment,
        PagePlan plan,
        CaptureRequest request,
        CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        var tracker = NetworkTracker.Attach(page, _time);
        await page.SetViewportSizeAsync(request.Width, request.Height);
        try
        {
            await OpenAsync(page, new Uri(environment, plan.RelativeUrl), plan, request.Timeout);
            var stable = await WaitStableAsync(page, tracker, request.Timeout - _time.GetElapsedTime(started), cancellationToken);
            var masked = request.Mask.Count > 0 || request.MaskTitle
                ? await page.EvaluateAsync<int>(Masking.Script, Masking.Argument(request.Mask, request.MaskTitle))
                : 0;
            return (await ShootAsync(page, plan, request, masked > 0), stable, masked);
        }
        catch (TimeoutException)
        {
            throw new D365Exception(BrowserErrorKeys.Timeout, new TranslationArgument("seconds", (int)request.Timeout.TotalSeconds));
        }
    }

    private static async Task OpenAsync(IPage page, Uri url, PagePlan plan, TimeSpan timeout)
    {
        var milliseconds = (float)timeout.TotalMilliseconds;
        try
        {
            await page.GotoAsync(url.AbsoluteUri, new() { Timeout = milliseconds });
        }
        catch (PlaywrightException)
        {
            throw new D365Exception(BrowserErrorKeys.NavigationFailed, new TranslationArgument("page", plan.RelativeUrl));
        }

        await page.Locator(plan.ReadySelector).First.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = milliseconds });
        if (plan.TabSelector is { } tab)
        {
            await page.Locator(tab).First.ClickAsync(new() { Timeout = milliseconds });
        }
    }

    private async Task<bool> WaitStableAsync(IPage page, NetworkTracker tracker, TimeSpan remaining, CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        while (!tracker.IsQuiet(_quiet) || await page.EvaluateAsync<bool>(ProgressScript))
        {
            if (_time.GetElapsedTime(started) >= remaining)
            {
                return false;
            }

            await Task.Delay(_poll, _time, cancellationToken);
        }

        return true;
    }

    private static async Task<byte[]> ShootAsync(IPage page, PagePlan plan, CaptureRequest request, bool masked)
    {
        ILocator[]? mask = masked ? [page.Locator(Masking.MarkedSelector)] : null;
        var style = request.HideNotifications ? PagePlan.NotificationSelector + " { display: none !important; }" : null;
        var timeout = (float)request.Timeout.TotalMilliseconds;
        if (request.Scope != CaptureScope.Element || plan.ElementSelector is null)
        {
            return await page.ScreenshotAsync(new()
            {
                FullPage = request.Scope == CaptureScope.FullPage,
                Mask = mask,
                MaskColor = Masking.Color,
                Style = style,
                Animations = ScreenshotAnimations.Disabled,
                Type = ScreenshotType.Png,
                Timeout = timeout,
            });
        }

        var element = page.Locator(plan.ElementSelector).Filter(new() { Visible = true }).First;
        if (await element.CountAsync() == 0)
        {
            throw new D365Exception(BrowserErrorKeys.ElementNotFound, new TranslationArgument("element", plan.ElementSelector));
        }

        return await element.ScreenshotAsync(new()
        {
            Mask = mask,
            MaskColor = Masking.Color,
            Style = style,
            Animations = ScreenshotAnimations.Disabled,
            Type = ScreenshotType.Png,
            Timeout = timeout,
        });
    }
}
