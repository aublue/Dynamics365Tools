// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Browser.Capture;

/// <summary>One screenshot to take.</summary>
public sealed record CaptureRequest
{
    /// <summary>Gets what to open and which part of it to show.</summary>
    public required CaptureTarget Target { get; init; }

    /// <summary>Gets how much of the page goes into the image.</summary>
    public CaptureScope Scope { get; init; } = CaptureScope.Element;

    /// <summary>Gets the viewport width in pixels.</summary>
    public int Width { get; init; } = 1600;

    /// <summary>Gets the viewport height in pixels.</summary>
    public int Height { get; init; } = 1000;

    /// <summary>Gets the language (LCID) to show the page in; null keeps the user's language.</summary>
    public int? Language { get; init; }

    /// <summary>Gets how long the page may take to become ready.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Gets the logical names of the columns whose values are painted over.</summary>
    public IReadOnlyList<string> Mask { get; init; } = [];

    /// <summary>Gets a value indicating whether the record title of a form is painted over as well.</summary>
    public bool MaskTitle { get; init; }

    /// <summary>Gets a value indicating whether the notification banner below the top bar is hidden.</summary>
    public bool HideNotifications { get; init; } = true;

    /// <summary>Gets the largest size of the preview image in bytes.</summary>
    public int PreviewBytes { get; init; } = 800_000;
}

/// <summary>A taken screenshot.</summary>
/// <param name="Png">The image in full resolution.</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
/// <param name="Preview">The image scaled down to the preview budget (the same bytes when it fits).</param>
/// <param name="PreviewWidth">The preview width in pixels.</param>
/// <param name="PreviewHeight">The preview height in pixels.</param>
/// <param name="RelativeUrl">The page that was opened, relative to the environment URL.</param>
/// <param name="Stable">The page went quiet (no requests, no progress indicators) before the timeout.</param>
/// <param name="MaskedElements">The number of elements that were painted over.</param>
public sealed record CaptureResult(
    byte[] Png,
    int Width,
    int Height,
    byte[] Preview,
    int PreviewWidth,
    int PreviewHeight,
    string RelativeUrl,
    bool Stable,
    int MaskedElements);

/// <summary>Takes screenshots of an environment; one browser per process, used by one capture at a time.</summary>
public interface IScreenshotBrowser : IAsyncDisposable
{
    /// <summary>Opens the page, waits until it is stable and takes the screenshot.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    /// <returns>The screenshot.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">A browser error key.</exception>
    Task<CaptureResult> CaptureAsync(CaptureRequest request, CancellationToken cancellationToken);
}
