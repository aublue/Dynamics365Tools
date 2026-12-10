// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Security.Claims;

namespace D365Tools.Mcp.Http.Security;

/// <summary>
/// Reads the caller from the claims of a validated Entra ID access token (raw claim names; inbound claim mapping is
/// off). Only the object id identifies a caller in audit lines and rate limit partitions; names, e-mail addresses and
/// tokens are never used.
/// </summary>
internal static class CallerClaims
{
    /// <summary>The object id of the user or service principal.</summary>
    public const string ObjectId = "oid";

    /// <summary>The app roles assigned to the caller.</summary>
    public const string Roles = "roles";

    /// <summary>The delegated scopes, space-separated.</summary>
    public const string Scopes = "scp";

    /// <summary>Gets the object id, or null when the token has none.</summary>
    /// <param name="user">The authenticated user.</param>
    /// <returns>The object id.</returns>
    public static string? ObjectIdOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.FindFirst(ObjectId)?.Value;
    }

    /// <summary>Returns whether the caller holds the app role.</summary>
    /// <param name="user">The authenticated user.</param>
    /// <param name="role">The role; null or empty never matches.</param>
    /// <returns><see langword="true"/> when the role is assigned.</returns>
    public static bool HasRole(ClaimsPrincipal user, string? role)
    {
        ArgumentNullException.ThrowIfNull(user);
        return !string.IsNullOrEmpty(role) && user.FindAll(Roles).Any(claim => string.Equals(claim.Value, role, StringComparison.Ordinal));
    }

    /// <summary>Returns whether the caller holds the delegated scope.</summary>
    /// <param name="user">The authenticated user.</param>
    /// <param name="scope">The scope; null or empty never matches.</param>
    /// <returns><see langword="true"/> when the scope was granted.</returns>
    public static bool HasScope(ClaimsPrincipal user, string? scope)
    {
        ArgumentNullException.ThrowIfNull(user);
        return !string.IsNullOrEmpty(scope)
            && user.FindAll(Scopes).SelectMany(claim => claim.Value.Split(' ')).Contains(scope, StringComparer.Ordinal);
    }
}
