// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Buffers.Text;
using System.Linq;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Writes;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Writes;

[TestClass]
public sealed class ConfirmationTokensTests
{
    private static readonly ConfirmationScope Scope = new("update", "ABC", "S1");

    private static ConfirmationTokens Tokens(ManualTime time, byte fill = 1) => new([.. Enumerable.Repeat(fill, 32)], time);

    private static string Key(Action action) => Assert.ThrowsExactly<D365Exception>(action).Error.ErrorCode;

    [TestMethod]
    public void Issue_ThenRedeem_WorksOnce()
    {
        var time = new ManualTime();
        var tokens = Tokens(time);

        var issued = tokens.Issue(Scope);
        tokens.Redeem(issued.Token, Scope);

        Assert.AreEqual(time.GetUtcNow() + TimeSpan.FromMinutes(5), issued.ExpiresAt);
        Assert.AreEqual("mcp.confirmation.used", Key(() => tokens.Redeem(issued.Token, Scope)));
    }

    [TestMethod]
    public void Issue_GivesDifferentTokensForTheSameScope()
    {
        var tokens = Tokens(new ManualTime());

        Assert.AreNotEqual(tokens.Issue(Scope).Token, tokens.Issue(Scope).Token);
    }

    [TestMethod]
    public void Redeem_JustBeforeExpiry_Works_AtExpiry_Fails()
    {
        var time = new ManualTime();
        var tokens = Tokens(time);
        var early = tokens.Issue(Scope);
        var late = tokens.Issue(Scope);

        time.Advance(ConfirmationTokens.Lifetime - TimeSpan.FromTicks(1));
        tokens.Redeem(early.Token, Scope);
        time.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual("mcp.confirmation.expired", Key(() => tokens.Redeem(late.Token, Scope)));
    }

    [TestMethod]
    public void Redeem_OtherScope_IsInvalid()
    {
        var tokens = Tokens(new ManualTime());
        var token = tokens.Issue(Scope).Token;

        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token, Scope with { Tool = "delete" })));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token, Scope with { Fingerprint = "ABD" })));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token, Scope with { Session = "S2" })));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token, new ConfirmationScope("updateA", "BC", "S1"))));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token, new ConfirmationScope("update", "ABCS", "1"))));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(token + ".x", Scope)));
        tokens.Redeem(token, Scope);
    }

    [TestMethod]
    public void Redeem_TokenOfAnotherKey_IsInvalid()
    {
        var time = new ManualTime();
        var token = Tokens(time, 2).Issue(Scope).Token;

        Assert.AreEqual("mcp.confirmation.invalid", Key(() => Tokens(time).Redeem(token, Scope)));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => ConfirmationTokens.CreateRandom(time).Redeem(token, Scope)));
    }

    [TestMethod]
    public void Redeem_ChangedExpiry_IsInvalid()
    {
        var time = new ManualTime();
        var tokens = Tokens(time);
        var parts = tokens.Issue(Scope).Token.Split('.');
        var body = Base64Url.DecodeFromChars(parts[0]);
        body[^1] ^= 1;

        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(Base64Url.EncodeToString(body) + "." + parts[1], Scope)));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("a.b.c")]
    [DataRow("!!!.???")]
    [DataRow("AAAA.AAAA")]
    public void Redeem_Malformed_IsInvalid(string token)
    {
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => Tokens(new ManualTime()).Redeem(token, Scope)));
    }

    [TestMethod]
    public void Redeem_WrongPartLengths_AreInvalid()
    {
        var tokens = Tokens(new ManualTime());
        var parts = tokens.Issue(Scope).Token.Split('.');
        var shortBody = Base64Url.EncodeToString(Base64Url.DecodeFromChars(parts[0]).AsSpan(1));
        var shortSignature = Base64Url.EncodeToString(Base64Url.DecodeFromChars(parts[1]).AsSpan(1));

        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(shortBody + "." + parts[1], Scope)));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(parts[0] + "." + shortSignature, Scope)));
        Assert.AreEqual("mcp.confirmation.invalid", Key(() => tokens.Redeem(parts[0] + "A." + parts[1], Scope)));
        tokens.Redeem(parts[0] + "." + parts[1], Scope);
    }

    [TestMethod]
    public void Redeem_ForgetsExpiredTokens()
    {
        var time = new ManualTime();
        var tokens = Tokens(time);
        tokens.Redeem(tokens.Issue(Scope).Token, Scope);
        time.Advance(TimeSpan.FromMinutes(4));
        tokens.Redeem(tokens.Issue(Scope).Token, Scope);
        Assert.AreEqual(2, tokens.RememberedCount);

        time.Advance(TimeSpan.FromMinutes(1));
        tokens.Redeem(tokens.Issue(Scope).Token, Scope);

        Assert.AreEqual(2, tokens.RememberedCount);
    }

    [TestMethod]
    public void Constructor_And_Arguments_AreValidated()
    {
        var time = new ManualTime();

        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfirmationTokens(null!, time));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ConfirmationTokens(new byte[31], time));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ConfirmationTokens(new byte[33], time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfirmationTokens(new byte[32], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Tokens(time).Issue(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Tokens(time).Redeem(null!, Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => Tokens(time).Redeem("a.b", null!));
    }

    [TestMethod]
    public void Constructor_CopiesTheKey()
    {
        var time = new ManualTime();
        var key = new byte[32];
        var tokens = new ConfirmationTokens(key, time);
        var token = tokens.Issue(Scope).Token;

        key[0] = 9;

        tokens.Redeem(token, Scope);
    }

    [TestMethod]
    public void RateLimiter_AllowsTheLimitPerMinute()
    {
        var time = new ManualTime();
        var limiter = new WriteRateLimiter(2, time);
        limiter.Acquire();
        time.Advance(TimeSpan.FromSeconds(20.5));
        limiter.Acquire();

        var error = Assert.ThrowsExactly<D365Exception>(limiter.Acquire).Error;

        Assert.AreEqual("mcp.write.rateLimited", error.ErrorCode);
        Assert.IsTrue(error.Arguments.TryGetValue("seconds", out var seconds));
        Assert.AreEqual(40, seconds);
        time.Advance(TimeSpan.FromSeconds(39.5) - TimeSpan.FromTicks(1));
        Assert.IsTrue(Assert.ThrowsExactly<D365Exception>(limiter.Acquire).Error.Arguments.TryGetValue("seconds", out var last));
        Assert.AreEqual(1, last);
        time.Advance(TimeSpan.FromTicks(1));
        limiter.Acquire();
        Assert.ThrowsExactly<D365Exception>(limiter.Acquire);
    }

    [TestMethod]
    public void RateLimiter_Validates()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WriteRateLimiter(0, new ManualTime()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WriteRateLimiter(1, null!));
        new WriteRateLimiter(1, new ManualTime()).Acquire();
    }

    [TestMethod]
    public void Session_HasRandomIdsAndTheSettingsLimit()
    {
        var time = new ManualTime();
        var settings = Fixtures.Settings() with { WriteRateLimit = 1 };
        var first = new WriteSession(settings, "env.example.invalid", time);
        var second = new WriteSession(settings, "env.example.invalid", time);

        Assert.AreEqual("env.example.invalid", first.Environment);
        Assert.AreEqual(32, first.Id.Length);
        Assert.AreNotEqual(first.Id, second.Id);
        first.RateLimiter.Acquire();
        Assert.ThrowsExactly<D365Exception>(first.RateLimiter.Acquire);
        var token = first.Tokens.Issue(Scope).Token;
        Assert.ThrowsExactly<D365Exception>(() => second.Tokens.Redeem(token, Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WriteSession(null!, "e", time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WriteSession(settings, null!, time));
        Assert.AreEqual(McpSettings.DefaultWriteRateLimit, new McpSettings { ProfileName = "p" }.WriteRateLimit);
    }
}
