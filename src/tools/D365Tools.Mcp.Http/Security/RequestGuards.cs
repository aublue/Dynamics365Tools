// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using D365Tools.Mcp.Http.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace D365Tools.Mcp.Http.Security;

/// <summary>
/// Request limits of the hosted server: browser requests (with an <c>Origin</c> header) are refused because the server
/// offers no CORS and must not be reachable from web pages (DNS rebinding); request bodies above the configured size
/// are refused; MCP requests are limited per caller (object id) within a fixed one-minute window.
/// </summary>
internal static class RequestGuards
{
    /// <summary>The name of the per-caller rate limit policy.</summary>
    public const string RateLimitPolicy = "per-caller";

    /// <summary>The rate limit window.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Registers the per-caller rate limiter.</summary>
    /// <param name="services">The services.</param>
    /// <param name="settings">The hosted settings.</param>
    public static void AddRateLimiting(IServiceCollection services, HttpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => Rejected(context.HttpContext);
            options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                // The caller policy runs first and guarantees the object id.
                CallerClaims.ObjectIdOf(context.User)!,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.RateLimit, Window = Window, QueueLimit = 0 }));
        });
    }

    /// <summary>Refuses browser requests and oversized bodies before authentication runs.</summary>
    /// <param name="context">The request.</param>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="maxBodyBytes">The maximum body size.</param>
    /// <returns>A task that completes with the response.</returns>
    public static Task Check(HttpContext context, RequestDelegate next, long maxBodyBytes)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (context.Request.Headers.ContainsKey(HeaderNames.Origin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        // Bodies without a length (chunked) are cut off by the server limit.
        if (context.Request.ContentLength > maxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return Task.CompletedTask;
        }

        return next(context);
    }

    private static ValueTask Rejected(HttpContext context)
    {
        context.Response.Headers.RetryAfter = ((int)Window.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        return ValueTask.CompletedTask;
    }
}
