// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace D365Tools.Mcp.Http.Tests.TestSupport;

/// <summary>
/// Issues access tokens signed with a key generated in the test process; nothing here talks to Entra ID. The tenant,
/// audience and object ids are invented.
/// </summary>
internal static class TestTokens
{
    public const string Tenant = "11111111-1111-1111-1111-111111111111";
    public const string Audience = "api://d365tools-mcp-test";
    public const string Role = "Mcp.Read";
    public const string WriteRole = "Mcp.Write";
    public const string Scope = "mcp.access";
    public const string Caller = "22222222-2222-2222-2222-222222222222";
    public const string OtherCaller = "33333333-3333-3333-3333-333333333333";

    public static readonly string Issuer = $"https://login.microsoftonline.com/{Tenant}/v2.0";

    public static RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

    private static RsaSecurityKey OtherKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

    /// <summary>A valid app-only token with the read role.</summary>
    public static string App(string caller = Caller, params string[] roles) =>
        Create(Claims(caller, roles.Length == 0 ? [Role] : roles));

    /// <summary>Creates a token; <paramref name="configure"/> changes the descriptor.</summary>
    public static string Create(Dictionary<string, object> claims, Action<SecurityTokenDescriptor>? configure = null, bool otherKey = false)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = claims,
            IssuedAt = DateTime.UtcNow.AddMinutes(-1),
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = DateTime.UtcNow.AddMinutes(30),
            SigningCredentials = new SigningCredentials(otherKey ? OtherKey : SigningKey, SecurityAlgorithms.RsaSha256),
        };
        configure?.Invoke(descriptor);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    public static Dictionary<string, object> Claims(string? caller = Caller, string[]? roles = null, string? scope = null)
    {
        var claims = new Dictionary<string, object> { ["tid"] = Tenant };
        if (caller is not null)
        {
            claims["oid"] = caller;
        }

        if (roles is not null)
        {
            claims["roles"] = roles;
        }

        if (scope is not null)
        {
            claims["scp"] = scope;
        }

        return claims;
    }
}
