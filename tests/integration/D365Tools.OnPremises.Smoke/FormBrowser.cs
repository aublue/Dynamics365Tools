// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace D365Tools.OnPremises.Smoke;

/// <summary>The rendered box of an element, in page pixels.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal sealed record ElementBox(double X, double Y, double Width, double Height)
{
    /// <summary>Returns whether the box lies within another box.</summary>
    /// <param name="outer">The other box.</param>
    /// <returns><see langword="true"/> when inside, with a pixel of tolerance.</returns>
    public bool Inside(ElementBox outer) =>
        X >= outer.X - 1 && Y >= outer.Y - 1 && X + Width <= outer.X + outer.Width + 1 && Y + Height <= outer.Y + outer.Height + 1;
}

/// <summary>
/// Firefox (Playwright) on the Unified Interface of an on-premises organization with Windows authentication. Firefox
/// cannot answer the NTLM challenge of the server itself, so every request of the page goes through an
/// <see cref="HttpClient"/> with the user's credentials (managed NTLM). <c>D365T_LIVE_HOST_ADDRESS</c> optionally
/// names the address the host of the URL resolves to, for labs without DNS.
/// </summary>
internal sealed class FormBrowser : IAsyncDisposable
{
    private static readonly HashSet<string> SkippedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "host", "connection", "content-length", "transfer-encoding", "keep-alive", "accept-encoding", "www-authenticate",
    };

    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;
    private readonly HttpClient _http;

    private FormBrowser(IPlaywright playwright, IBrowser browser, HttpClient http, IPage page)
    {
        _playwright = playwright;
        _browser = browser;
        _http = http;
        Page = page;
    }

    /// <summary>Gets the page.</summary>
    public IPage Page { get; }

    /// <summary>Installs Firefox when needed and opens a page.</summary>
    /// <param name="user">The user as DOMAIN\name.</param>
    /// <param name="password">The password.</param>
    /// <param name="hostAddress">The address to connect to instead of resolving the host, or null.</param>
    /// <returns>The browser.</returns>
    public static async Task<FormBrowser> OpenAsync(string user, string password, string? hostAddress)
    {
        AppContext.SetSwitch("System.Net.Security.UseManagedNtlm", true);
        if (Microsoft.Playwright.Program.Main(["install", "firefox"]) != 0)
        {
            throw new InvalidOperationException("Firefox could not be installed for Playwright.");
        }

        var parts = user.Split('\\', 2);
        var credential = parts.Length == 2 ? new NetworkCredential(parts[1], password, parts[0]) : new NetworkCredential(user, password);
        var handler = new SocketsHttpHandler { Credentials = credential, AllowAutoRedirect = false, UseCookies = false };
        if (hostAddress is not null)
        {
            handler.ConnectCallback = (context, token) => ConnectAsync(IPAddress.Parse(hostAddress), context.DnsEndPoint.Port, token);
        }

        var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Firefox.LaunchAsync();
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1600, Height = 1000 }, ServiceWorkers = ServiceWorkerPolicy.Block });
        await context.RouteAsync("**/*", route => ForwardAsync(http, route, hostAddress));
        return new FormBrowser(playwright, browser, http, await context.NewPageAsync());
    }

    /// <summary>Opens a URL and waits until the form has rendered.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="waitFor">A selector that appears once the form is ready.</param>
    /// <returns>A task.</returns>
    public async Task GoAsync(string url, string waitFor)
    {
        await Page.GotoAsync(url, new() { Timeout = 180_000 });
        await Page.WaitForSelectorAsync(waitFor, new() { Timeout = 180_000 });
        await Page.WaitForTimeoutAsync(5_000);
    }

    /// <summary>Selects a tab of the form.</summary>
    /// <param name="tab">The tab name.</param>
    /// <returns>A task.</returns>
    public async Task SelectTabAsync(string tab)
    {
        await Page.ClickAsync("[data-id='tablist-" + tab + "']");
        await Page.WaitForTimeoutAsync(4_000);
    }

    /// <summary>The visible box of the first element that matches one of the selectors, or null when none is visible.</summary>
    /// <param name="selectors">The CSS selectors to try in order.</param>
    /// <returns>The box.</returns>
    public async Task<ElementBox?> BoxAsync(params string[] selectors)
    {
        foreach (var selector in selectors)
        {
            foreach (var element in await Page.QuerySelectorAllAsync(selector))
            {
                if (await element.BoundingBoxAsync() is { Width: > 0, Height: > 0 } box)
                {
                    return new ElementBox(box.X, box.Y, box.Width, box.Height);
                }
            }
        }

        return null;
    }

    /// <summary>Saves a screenshot of the whole page.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A task.</returns>
    public Task ScreenshotAsync(string path) => Page.ScreenshotAsync(new() { Path = path, FullPage = true });

    /// <summary>Saves the page markup, for looking into a failed check.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A task.</returns>
    public async Task SaveAsync(string path) => await System.IO.File.WriteAllTextAsync(path, await Page.ContentAsync());

    public async ValueTask DisposeAsync()
    {
        await _browser.CloseAsync();
        _playwright.Dispose();
        _http.Dispose();
    }

    private static async ValueTask<System.IO.Stream> ConnectAsync(IPAddress address, int port, CancellationToken token)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(address, port, token);
        return new NetworkStream(socket, ownsSocket: true);
    }

    // The NTLM handshake looks up the service name of the host, so a lab without DNS sends to the address with the host header.
    private static async Task ForwardAsync(HttpClient http, IRoute route, string? hostAddress)
    {
        var request = route.Request;
        var target = new UriBuilder(request.Url);
        var host = target.Host;
        if (hostAddress is not null)
        {
            target.Host = hostAddress;
        }

        using var message = new HttpRequestMessage(new HttpMethod(request.Method), target.Uri);
        message.Headers.Host = host;
        if (request.PostDataBuffer is { } body)
        {
            message.Content = new ByteArrayContent(body);
        }

        foreach (var (name, value) in (await request.AllHeadersAsync()).Where(header => !SkippedHeaders.Contains(header.Key)))
        {
            if (!message.Headers.TryAddWithoutValidation(name, value))
            {
                message.Content?.Headers.TryAddWithoutValidation(name, value);
            }
        }

        using var response = await http.SendAsync(message);
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(header => !SkippedHeaders.Contains(header.Key))
            .ToDictionary(header => header.Key, header => string.Join(header.Key.Equals("set-cookie", StringComparison.OrdinalIgnoreCase) ? "\n" : ", ", header.Value));
        await route.FulfillAsync(new() { Status = (int)response.StatusCode, Headers = headers, BodyBytes = await response.Content.ReadAsByteArrayAsync() });
    }
}
