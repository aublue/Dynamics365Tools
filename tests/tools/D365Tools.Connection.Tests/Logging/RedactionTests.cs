// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Logging;

[TestClass]
public sealed class RedactionTests
{
    private const string Jwt = "eyJhbGciOiJSUzI1NiJ9.eyJzdWIiOiIxMjMifQ.c2lnbmF0dXJl";

    [TestMethod]
    [DataRow(null, "")]
    [DataRow("", "")]
    [DataRow("nothing secret here", "nothing secret here")]
    [DataRow("token " + Jwt + " end", "token [redacted] end")]
    [DataRow("Authorization: Bearer abc.DEF-123_~+/xyz==", "Authorization: Bearer [redacted]")]
    [DataRow("authorization: bearer opaque", "authorization: bearer [redacted]")]
    [DataRow("client_secret=s3cret&scope=x", "client_secret=[redacted]&scope=x")]
    [DataRow("grant_type=password&username=u&password=hunter2", "grant_type=password&username=u&password=[redacted]")]
    [DataRow("{\"access_token\":\"abc\",\"refresh_token\": \"def\"}", "{\"access_token\":[redacted],\"refresh_token\": [redacted]}")]
    [DataRow("AuthType=ClientSecret;ClientSecret=s3cret;Url=https://x", "AuthType=ClientSecret;ClientSecret=[redacted];Url=https://x")]
    [DataRow("Password='p w';x=1", "Password=[redacted];x=1")]
    [DataRow("id_token=a client_assertion=b assertion=c code=d device_code=e pwd=f secret: g", "id_token=[redacted] client_assertion=[redacted] assertion=[redacted] code=[redacted] device_code=[redacted] pwd=[redacted] secret: [redacted]")]
    [DataRow("ErrorCode: invalid_grant", "ErrorCode: invalid_grant")]
    public void Redact_RemovesSecrets(string? input, string expected)
    {
        Assert.AreEqual(expected, SecretRedactor.Redact(input));
    }

    [TestMethod]
    [DataRow("/home/jane/.cache/x.log at /home/jane", "~/.cache/x.log at ~")]
    [DataRow("/home/jane/", "~/")]
    [DataRow("/opt/other", "/opt/other")]
    public void HideHome_ReplacesTheHomeDirectoryByATilde(string input, string expected)
    {
        Assert.AreEqual(expected, SecretRedactor.HideHome(input, "/home/jane"));
        Assert.AreEqual(expected, SecretRedactor.HideHome(input, "/home/jane/"));
    }

    [TestMethod]
    public void HideHome_ReplacesAShortHome()
    {
        Assert.AreEqual("~/b", SecretRedactor.HideHome("/a/b", "/a"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/")]
    public void HideHome_IgnoresAnUnknownOrRootHome(string home)
    {
        Assert.AreEqual("/a/b", SecretRedactor.HideHome("/a/b", home));
    }

    [TestMethod]
    public void Redact_HidesTheRealHomeDirectory()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.IsFalse(SecretRedactor.Redact($"at {home}/.dotnet/x").Contains(home, StringComparison.Ordinal) && home.Length > 1);
    }

    [TestMethod]
    public void Describe_RedactsMessageAndNamesType()
    {
        var description = SecretRedactor.Describe(new InvalidOperationException("password=hunter2"));

        Assert.AreEqual("System.InvalidOperationException: password=[redacted]", description);
        Assert.ThrowsExactly<ArgumentNullException>(() => SecretRedactor.Describe(null!));
    }

    [TestMethod]
    public void RedactingLogger_Log_ForwardsRedactedMessageWithoutException()
    {
        var inner = Substitute.For<ILogger>();
        inner.IsEnabled(LogLevel.Information).Returns(true);
        var logger = new RedactingLogger(inner);

        logger.Log(LogLevel.Information, new EventId(7), "state", new InvalidOperationException("Bearer abc"), (_, _) => "token " + Jwt);

        inner.Received(1).Log(
            LogLevel.Information,
            new EventId(7),
            Arg.Is<string>(text => text == "token [redacted] | System.InvalidOperationException: Bearer [redacted]"),
            null,
            Arg.Is<Func<string, Exception?, string>>(format => format("x", null) == "x"));
    }

    [TestMethod]
    public void RedactingLogger_LogWithoutException_ForwardsMessageOnly()
    {
        var inner = Substitute.For<ILogger>();
        inner.IsEnabled(LogLevel.Warning).Returns(true);

        new RedactingLogger(inner).Log(LogLevel.Warning, default, 1, null, (_, _) => "password=x");

        inner.Received(1).Log(LogLevel.Warning, default, "password=[redacted]", null, Arg.Any<Func<string, Exception?, string>>());
    }

    [TestMethod]
    public void RedactingLogger_Disabled_DoesNotFormat()
    {
        var inner = Substitute.For<ILogger>();
        var formatted = false;

        new RedactingLogger(inner).Log(LogLevel.Debug, default, 1, null, (_, _) =>
        {
            formatted = true;
            return "x";
        });

        Assert.IsFalse(formatted);
        inner.DidNotReceiveWithAnyArgs().Log(default, default, Arg.Any<string>(), null, null!);
    }

    [TestMethod]
    public void RedactingLogger_IsEnabledAndScope_Delegate()
    {
        var inner = Substitute.For<ILogger>();
        inner.IsEnabled(LogLevel.Error).Returns(true);
        using var scope = Substitute.For<IDisposable>();
        inner.BeginScope("client_secret=[redacted]").Returns(scope);
        var logger = new RedactingLogger(inner);

        Assert.IsTrue(logger.IsEnabled(LogLevel.Error));
        Assert.IsFalse(logger.IsEnabled(LogLevel.Trace));
        Assert.AreSame(scope, logger.BeginScope("client_secret=abc"));
    }

    [TestMethod]
    public void RedactingLogger_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RedactingLogger(null!));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new RedactingLogger(Substitute.For<ILogger>()).Log(LogLevel.Error, default, 1, null, null!));
    }
}
