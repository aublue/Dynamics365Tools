// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading.Tasks;
using D365Tools.Browser.Routing;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Playwright;

namespace D365Tools.Browser.Hosting;

/// <summary>
/// A running headless Firefox with one browser context whose requests all go through the <see cref="EnvironmentRouter"/>.
/// Service workers are blocked, because their requests would bypass the router. Owns the driver, the browser and the
/// authenticated client.
/// </summary>
internal sealed class BrowserSession : IAsyncDisposable
{
    private const string MissingExecutable = "Executable doesn't exist";

    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;
    private readonly EnvironmentClient _client;

    private BrowserSession(IPlaywright playwright, IBrowser browser, IBrowserContext context, EnvironmentClient client)
    {
        _playwright = playwright;
        _browser = browser;
        _client = client;
        Context = context;
    }

    /// <summary>Gets the browser context.</summary>
    public IBrowserContext Context { get; }

    /// <summary>Gets the authenticated client of the environment.</summary>
    public EnvironmentClient Client => _client;

    /// <summary>Starts Firefox.</summary>
    /// <param name="playwright">The started driver; disposed with the session or when the start fails.</param>
    /// <param name="environment">The environment URL.</param>
    /// <param name="client">The authenticated client; disposed with the session or when the start fails.</param>
    /// <returns>The session.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.NotInstalled"/> or <see cref="BrowserErrorKeys.StartFailed"/>.</exception>
    public static async Task<BrowserSession> StartAsync(IPlaywright playwright, Uri environment, EnvironmentClient client)
    {
        try
        {
            var browser = await playwright.Firefox.LaunchAsync(new() { Headless = true });
            var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block, AcceptDownloads = false });
            var router = new EnvironmentRouter(environment, client);
            await context.RouteAsync("**/*", router.HandleAsync);
            return new BrowserSession(playwright, browser, context, client);
        }
        catch (PlaywrightException exception)
        {
            playwright.Dispose();
            client.Dispose();
            throw exception.Message.Contains(MissingExecutable, StringComparison.Ordinal)
                ? new D365Exception(BrowserErrorKeys.NotInstalled, new TranslationArgument("command", DriverSetup.InstallCommand))
                : new D365Exception(BrowserErrorKeys.StartFailed);
        }
    }

    /// <summary>Closes the browser and stops the driver.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _browser.CloseAsync();
        }
        catch (PlaywrightException)
        {
            // The browser is already gone (crashed or killed); the driver is stopped below either way.
        }

        _playwright.Dispose();
        _client.Dispose();
    }
}
