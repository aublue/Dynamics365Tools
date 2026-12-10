// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text.RegularExpressions;

namespace D365Tools.Connection.Logging;

/// <summary>
/// Removes tokens and secrets from text before it is logged: JWTs, bearer tokens, and the values of secret-like
/// keys in query strings, form bodies, JSON and connection strings (<c>client_secret</c>, <c>password</c>,
/// <c>access_token</c>, <c>refresh_token</c>, <c>id_token</c>, <c>client_assertion</c>, <c>secret</c>, ...).
/// </summary>
public static partial class SecretRedactor
{
    /// <summary>The text that replaces a removed value.</summary>
    public const string Mask = "[redacted]";

    /// <summary>Redacts <paramref name="text"/>.</summary>
    /// <param name="text">The text; may be null.</param>
    /// <returns>The redacted text; empty for null.</returns>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var withoutJwts = Jwt().Replace(HideHome(text), Mask);
        var withoutBearer = Bearer().Replace(withoutJwts, "$1" + Mask);
        return KeyValue().Replace(withoutBearer, "$1" + Mask);
    }

    /// <summary>Replaces the home directory of the current user by <c>~</c>, so local paths do not leak into logs.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without the home directory.</returns>
    internal static string HideHome(string text) => HideHome(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    internal static string HideHome(string text, string home)
    {
        var trimmed = home.TrimEnd('/', '\\');
        return trimmed.Length < 2 ? text : text.Replace(trimmed, "~", StringComparison.Ordinal);
    }

    // header.payload.signature, each part base64url; JWT headers always start with "eyJ" ('{"').
    [GeneratedRegex(@"eyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]*", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(\bBearer\s+)[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Bearer();

    // key=value, key: value, "key": "value", key='value'; a quoted value ends at its closing quote, an unquoted
    // one at a separator or whitespace.
    [GeneratedRegex(
        @"(\b(?:client_?secret|password|pwd|access_?token|refresh_?token|id_?token|client_?assertion|assertion|secret|code|device_code)""?\s*[=:]\s*)(?:""[^""]*""|'[^']*'|[^""'&;,\s}]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        1000)]
    private static partial Regex KeyValue();

    /// <summary>Redacts the type and message of an exception (never the stack trace or inner data).</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>A single redacted line.</returns>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.GetType().FullName + ": " + Redact(exception.Message);
    }
}
