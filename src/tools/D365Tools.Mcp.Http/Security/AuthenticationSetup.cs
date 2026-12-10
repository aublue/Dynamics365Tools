// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.Mcp.Http.Configuration;
using D365Tools.Mcp.Server;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

namespace D365Tools.Mcp.Http.Security;

/// <summary>
/// Inbound authentication: Entra ID access tokens (JWT bearer) of one tenant and audience, plus the MCP protected
/// resource metadata. Every endpoint except the health check needs an authenticated caller with an object id and the
/// required app role or delegated scope.
/// </summary>
internal static class AuthenticationSetup
{
    /// <summary>The name of the authorization policy of the MCP endpoint.</summary>
    public const string Policy = "mcp-caller";

    /// <summary>Registers authentication and authorization.</summary>
    /// <param name="services">The services.</param>
    /// <param name="settings">The hosted settings.</param>
    public static void Add(IServiceCollection services, HttpSettings settings)
    {
        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options => ConfigureBearer(options, settings))
            .AddMcp(options => options.ResourceMetadata = ResourceMetadata(settings));
        var policy = CallerPolicy(settings);
        services.AddAuthorizationBuilder()
            .AddPolicy(Policy, policy)
            .SetFallbackPolicy(policy);
    }

    /// <summary>Builds the caller policy: authenticated, with object id, and with the required role or scope.</summary>
    /// <param name="settings">The hosted settings.</param>
    /// <returns>The policy.</returns>
    public static AuthorizationPolicy CallerPolicy(HttpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(CallerClaims.ObjectId)
            .RequireAssertion(context =>
                CallerClaims.HasRole(context.User, settings.RequiredRole) || CallerClaims.HasScope(context.User, settings.RequiredScope))
            .Build();
    }

    // Signed tokens, expiry and lifetime are required by the TokenValidationParameters defaults.
    internal static void ConfigureBearer(JwtBearerOptions options, HttpSettings settings)
    {
        var issuer = settings.Authority.ToString();
        options.Authority = issuer;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudiences = settings.Audiences,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        };
    }

    internal static ProtectedResourceMetadata ResourceMetadata(HttpSettings settings) => new()
    {
        Resource = settings.Resource?.ToString(),
        AuthorizationServers = [settings.Authority.ToString()],
        ScopesSupported = string.IsNullOrEmpty(settings.RequiredScope)
            ? []
            : [.. settings.Audiences.Take(1).Select(audience => audience + "/" + settings.RequiredScope)],
        BearerMethodsSupported = ["header"],
        ResourceName = DataverseMcpServer.Name,
    };
}
