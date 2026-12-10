// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using D365Tools.Runtime.Errors;

namespace D365Tools.Mcp.Writes;

/// <summary>What a confirmation token is bound to.</summary>
/// <param name="Tool">The tool name.</param>
/// <param name="Fingerprint">The hash of the tool arguments without the token.</param>
/// <param name="Session">The session id.</param>
internal sealed record ConfirmationScope(string Tool, string Fingerprint, string Session);

/// <summary>An issued token and when it expires.</summary>
/// <param name="Token">The token text.</param>
/// <param name="ExpiresAt">The expiry time.</param>
internal sealed record IssuedToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Single-use confirmation tokens for write tools. A token is a random nonce plus its expiry, signed with HMAC-SHA256
/// over the nonce, the expiry and the scope (tool, argument hash, session). The key is random per process and never
/// leaves it, so tokens of another process or a changed argument fail the signature check. Redeemed nonces are kept
/// until they expire, so each token works once. Tokens are never logged or audited.
/// </summary>
internal sealed class ConfirmationTokens
{
    /// <summary>How long a token is valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private const int NonceLength = 16;
    private const int BodyLength = NonceLength + sizeof(long);
    private const int SignatureLength = 32;
    private const int KeyLength = 32;

    private readonly byte[] _key;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, DateTimeOffset> _redeemed = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public ConfirmationTokens(byte[] key, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = key.Length == KeyLength ? [.. key] : throw new ArgumentOutOfRangeException(nameof(key));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>Creates the tokens with a new random key.</summary>
    /// <param name="time">The clock.</param>
    /// <returns>The tokens.</returns>
    public static ConfirmationTokens CreateRandom(TimeProvider time) => new(RandomNumberGenerator.GetBytes(KeyLength), time);

    /// <summary>Issues a token for the scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The token and its expiry.</returns>
    public IssuedToken Issue(ConfirmationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var expiresAt = _time.GetUtcNow() + Lifetime;
        var body = new byte[BodyLength];
        RandomNumberGenerator.Fill(body.AsSpan(0, NonceLength));
        BinaryPrimitives.WriteInt64BigEndian(body.AsSpan(NonceLength), expiresAt.UtcTicks);
        return new IssuedToken(Base64Url.EncodeToString(body) + "." + Base64Url.EncodeToString(Sign(body, scope)), expiresAt);
    }

    /// <summary>Checks a token against the scope and marks it as used.</summary>
    /// <param name="token">The token text.</param>
    /// <param name="scope">The scope of the current call.</param>
    /// <exception cref="D365Exception">
    /// <see cref="McpErrorKeys.ConfirmationInvalid"/>, <see cref="McpErrorKeys.ConfirmationExpired"/> or
    /// <see cref="McpErrorKeys.ConfirmationUsed"/>.
    /// </exception>
    public void Redeem(string token, ConfirmationScope scope)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(scope);
        var (body, signature) = Parse(token);
        if (!CryptographicOperations.FixedTimeEquals(signature, Sign(body, scope)))
        {
            throw new D365Exception(McpErrorKeys.ConfirmationInvalid);
        }

        var expiresAt = new DateTimeOffset(BinaryPrimitives.ReadInt64BigEndian(body.AsSpan(NonceLength)), TimeSpan.Zero);
        var now = _time.GetUtcNow();
        if (now >= expiresAt)
        {
            throw new D365Exception(McpErrorKeys.ConfirmationExpired);
        }

        MarkUsed(Convert.ToHexString(body, 0, NonceLength), expiresAt, now);
    }

    private void MarkUsed(string nonce, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        lock (_gate)
        {
            foreach (var expired in _redeemed.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList())
            {
                _redeemed.Remove(expired);
            }

            if (!_redeemed.TryAdd(nonce, expiresAt))
            {
                throw new D365Exception(McpErrorKeys.ConfirmationUsed);
            }
        }
    }

    /// <summary>Gets the number of remembered redeemed tokens (for tests of the cleanup).</summary>
    internal int RememberedCount
    {
        get
        {
            lock (_gate)
            {
                return _redeemed.Count;
            }
        }
    }

    private byte[] Sign(byte[] body, ConfirmationScope scope)
    {
        var bound = Encoding.UTF8.GetBytes(scope.Tool + "\n" + scope.Fingerprint + "\n" + scope.Session);
        byte[] message = [.. body, .. bound];
        return HMACSHA256.HashData(_key, message);
    }

    private static (byte[] Body, byte[] Signature) Parse(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2
            || Decode(parts[0]) is not { Length: BodyLength } body
            || Decode(parts[1]) is not { Length: SignatureLength } signature)
        {
            throw new D365Exception(McpErrorKeys.ConfirmationInvalid);
        }

        return (body, signature);
    }

    private static byte[]? Decode(string text) => Base64Url.IsValid(text) ? Base64Url.DecodeFromChars(text) : null;
}
