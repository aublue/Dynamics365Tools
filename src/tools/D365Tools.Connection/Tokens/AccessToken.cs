// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Runtime.Errors;

namespace D365Tools.Connection.Tokens;

/// <summary>
/// An access token with its expiry. <see cref="ToString"/> never shows the token, so accidental logging
/// or string interpolation cannot leak it.
/// </summary>
public sealed class AccessToken
{
    /// <summary>Creates the token.</summary>
    /// <param name="value">The bearer token.</param>
    /// <param name="expiresOn">When the token expires.</param>
    public AccessToken(string value, DateTimeOffset expiresOn)
    {
        Value = Guard.NotNullOrEmpty(value);
        ExpiresOn = expiresOn;
    }

    /// <summary>Gets the bearer token. Never log it.</summary>
    public string Value { get; }

    /// <summary>Gets when the token expires.</summary>
    public DateTimeOffset ExpiresOn { get; }

    /// <summary>Describes the token without its value.</summary>
    /// <returns>A redacted description.</returns>
    public override string ToString() => $"AccessToken([redacted], expires {ExpiresOn:O})";
}
