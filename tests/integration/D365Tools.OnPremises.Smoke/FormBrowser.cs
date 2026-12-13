// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Hosting;
using D365Tools.Browser.Routing;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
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
/// Firefox (Playwright) on the Unified Interface of an on-premises organization with Windows authentication, built on
/// the browser component of the screenshot tool (ADR 0060): every request of the page to the organization goes through
/// an authenticated client with managed NTLM, other hosts are blocked. <c>D365T_LIVE_HOST_ADDRESS</c> optionally names
/// the address the host of the URL resolves to, for labs without DNS.
/// </summary>
internal sealed class FormBrowser : IAsyncDisposable
{
    private readonly BrowserSession _session;

    private FormBrowser(BrowserSession session, IPage page)
    {
        _session = session;
        Page = page;
    }

    /// <summary>Gets the page.</summary>
    public IPage Page { get; }

    /// <summary>Installs Firefox when needed and opens a page.</summary>
    /// <param name="url">The organization URL.</param>
    /// <param name="user">The user as DOMAIN\name; the password comes from <c>D365T_LIVE_PASSWORD</c>.</param>
    /// <param name="hostAddress">The address to connect to instead of resolving the host, or null.</param>
    /// <returns>The browser.</returns>
    public static async Task<FormBrowser> OpenAsync(string url, string user, string? hostAddress)
    {
        var environment = new ProcessEnvironmentVariables();
        new DriverSetup(environment).InstallFirefox();
        var profile = new ConnectionProfile
        {
            Name = "live",
            EnvironmentUrl = SharedBrowser.Normalize(new Uri(url)),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = user, SecretReference = "env:D365T_LIVE_PASSWORD" },
        };
        var secrets = new SecretResolver([new EnvironmentSecretSource(environment)]);
        var client = await EnvironmentClient.CreateAsync(profile, secrets, hostAddress is null ? null : IPAddress.Parse(hostAddress), CancellationToken.None);
        var session = await BrowserSession.StartAsync(await Playwright.CreateAsync(), profile.EnvironmentUrl, client);
        var page = await session.Context.NewPageAsync();
        await page.SetViewportSizeAsync(1600, 1000);
        return new FormBrowser(session, page);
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

    public ValueTask DisposeAsync() => _session.DisposeAsync();
}
