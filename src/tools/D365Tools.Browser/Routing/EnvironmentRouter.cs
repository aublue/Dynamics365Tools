// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace D365Tools.Browser.Routing;

/// <summary>What happens to one request of the page.</summary>
public enum RouteDecision
{
    /// <summary>The request goes to the environment through the authenticated HTTP client.</summary>
    Forward,

    /// <summary>A static asset of a fixed public host (icon fonts); the browser loads it itself, without credentials.</summary>
    Direct,

    /// <summary>Everything else is aborted: no request leaves for another host.</summary>
    Block,
}

/// <summary>
/// Routes every request of the page. Requests to the environment's origin go through an <see cref="HttpClient"/> that
/// signs in (Firefox cannot answer the NTLM challenge itself); the client never sees another host, so credentials
/// cannot leak. Icon fonts of the Unified Interface come from a public content delivery network and are loaded
/// without credentials; telemetry and any other host are blocked.
/// </summary>
internal sealed class EnvironmentRouter
{
    private static readonly HashSet<string> AssetHosts = new(StringComparer.OrdinalIgnoreCase) { "spoprod-a.akamaihd.net", "res-1.cdn.office.net" };

    private static readonly HashSet<string> SkippedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "host", "connection", "content-length", "transfer-encoding", "keep-alive", "accept-encoding", "www-authenticate", "authorization",
    };

    private readonly Uri _environment;
    private readonly EnvironmentClient _client;

    public EnvironmentRouter(Uri environment, EnvironmentClient client)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>Decides what happens to a request.</summary>
    /// <param name="environment">The environment URL.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="url">The requested URL.</param>
    /// <returns>The decision.</returns>
    public static RouteDecision Decide(Uri environment, string method, Uri url)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(url);
        if (url.IsAbsoluteUri && Uri.Compare(url, environment, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0)
        {
            return RouteDecision.Forward;
        }

        var asset = url.IsAbsoluteUri && url.Scheme == Uri.UriSchemeHttps && AssetHosts.Contains(url.Host)
            && url.AbsolutePath.StartsWith("/files/fabric/assets/", StringComparison.Ordinal) && method == "GET";
        return asset ? RouteDecision.Direct : RouteDecision.Block;
    }

    /// <summary>Handles one request of the page.</summary>
    /// <param name="route">The route.</param>
    /// <returns>A task.</returns>
    public Task HandleAsync(IRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        var request = route.Request;
        return Decide(_environment, request.Method, new Uri(request.Url)) switch
        {
            RouteDecision.Forward => ForwardAsync(route),
            RouteDecision.Direct => route.ContinueAsync(),
            _ => route.AbortAsync("blockedbyclient"),
        };
    }

    private async Task ForwardAsync(IRoute route)
    {
        using var message = await MessageAsync(route.Request);
        HttpResponseMessage response;
        try
        {
            response = await _client.SendAsync(message, CancellationToken.None);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // The environment is unreachable or slow; the page sees a failed request instead of a hanging one.
            await route.AbortAsync("failed");
            return;
        }

        using (response)
        {
            var headers = response.Headers.Concat(response.Content.Headers)
                .Where(header => !SkippedHeaders.Contains(header.Key))
                .ToDictionary(header => header.Key, header => string.Join(header.Key.Equals("set-cookie", StringComparison.OrdinalIgnoreCase) ? "\n" : ", ", header.Value));
            await route.FulfillAsync(new() { Status = (int)response.StatusCode, Headers = headers, BodyBytes = await response.Content.ReadAsByteArrayAsync() });
        }
    }

    private static async Task<HttpRequestMessage> MessageAsync(IRequest request)
    {
        var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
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

        return message;
    }
}
