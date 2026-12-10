// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Http.Hosting;
using D365Tools.Mcp.Http.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Http.Tests.Hosting;

[TestClass]
public sealed class HostingSupportTests
{
    [TestMethod]
    public void Logger_WritesRedactedJsonLines()
    {
        var output = new StringWriter();
        var time = new FixedTime(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
        using var provider = new JsonLineLoggerProvider(output, time);
        var logger = provider.CreateLogger("category");
        var token = TestTokens.App();

        logger.Log(LogLevel.Warning, new EventId(7), "sent Bearer " + token, new InvalidOperationException("client_secret=abc"), (state, _) => state);

        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;
        Assert.AreEqual("2026-12-10T08:00:00+00:00", root.GetProperty("time").GetString());
        Assert.AreEqual("Warning", root.GetProperty("level").GetString());
        Assert.AreEqual("category", root.GetProperty("category").GetString());
        Assert.AreEqual(7, root.GetProperty("eventId").GetInt32());
        Assert.AreEqual("sent Bearer [redacted]", root.GetProperty("message").GetString());
        Assert.AreEqual("System.InvalidOperationException: client_secret=[redacted]", root.GetProperty("exception").GetString());
        Assert.DoesNotContain(token, output.ToString());
    }

    [TestMethod]
    public void Logger_LeavesOutMissingExceptions_AndScopes()
    {
        var output = new StringWriter();
        using var provider = new JsonLineLoggerProvider(output, TimeProvider.System);
        var logger = provider.CreateLogger("category");

        Assert.IsNull(logger.BeginScope("scope"));
        logger.LogInformation("plain");

        Assert.AreEqual(1, output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.DoesNotContain("exception", output.ToString());
    }

    [TestMethod]
    public void Logger_IgnoresLevelNone()
    {
        var output = new StringWriter();
        using var provider = new JsonLineLoggerProvider(output, TimeProvider.System);
        var logger = provider.CreateLogger("category");

        Assert.IsTrue(logger.IsEnabled(LogLevel.Trace));
        Assert.IsFalse(logger.IsEnabled(LogLevel.None));
        logger.Log(LogLevel.None, default, "nothing", null, (state, _) => state);

        Assert.AreEqual(string.Empty, output.ToString());
    }

    [TestMethod]
    public void Logger_RejectsNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new JsonLineLoggerProvider(null!, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new JsonLineLoggerProvider(TextWriter.Null, null!));
        using var provider = new JsonLineLoggerProvider(TextWriter.Null, TimeProvider.System);
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.CreateLogger("c").Log<string>(LogLevel.Information, default, "s", null, null!));
    }

    [TestMethod]
    public void Logger_FlushesEveryLine()
    {
        var output = new FlushCountingWriter();
        using var provider = new JsonLineLoggerProvider(output, TimeProvider.System);

        provider.CreateLogger("category").LogWarning("one");
        provider.CreateLogger("category").LogWarning("two");

        Assert.AreEqual(2, output.Flushes);
    }

    [TestMethod]
    public void Setup_RejectsNullArguments()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        var settings = D365Tools.Mcp.Http.Configuration.HttpSettingsParser.Parse(
            TestApp.Environment(TestApp.Variables()), new D365Tools.Mcp.Configuration.McpSettings { ProfileName = "hosted" });
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.AuthenticationSetup.Add(null!, settings));
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.AuthenticationSetup.Add(services, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.AuthenticationSetup.CallerPolicy(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.RequestGuards.AddRateLimiting(services, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.RequestGuards.Check(null!, _ => Task.CompletedTask, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => D365Tools.Mcp.Http.Security.RequestGuards.Check(new Microsoft.AspNetCore.Http.DefaultHttpContext(), null!, 1));
    }

    [TestMethod]
    public void HostedEnvironment_DefaultsOnlyTheProfile()
    {
        var inner = new ProcessEnvironmentVariables(name => name == "SET" ? "value" : null);
        var hosted = new HostedServices.HostedEnvironment(inner);

        Assert.AreEqual("hosted", hosted.Read("DVT_MCP_PROFILE"));
        Assert.AreEqual("value", hosted.Read("SET"));
        Assert.IsNull(hosted.Read("DVT_MCP_PROFILES"));
        Assert.AreEqual("named", new HostedServices.HostedEnvironment(new ProcessEnvironmentVariables(_ => "named")).Read("DVT_MCP_PROFILE"));
    }

    [TestMethod]
    public async Task NoUserTokenCache_RefusesUserCaches()
    {
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => HostedServices.NoUserTokenCache.Instance.AttachAsync(null!));
    }

    [TestMethod]
    [DataRow(AuthenticationKind.DeviceCode)]
    [DataRow(AuthenticationKind.InteractiveBrowser)]
    [DataRow(AuthenticationKind.UsernamePassword)]
    [DataRow(AuthenticationKind.Certificate)]
    public async Task Connections_OfferOnlyAppOnlySignIns(AuthenticationKind kind)
    {
        var connections = HostedServices.Connections(TestApp.Environment(new()), NullLogger.Instance);
        var profile = new ConnectionProfile
        {
            Name = "hosted",
            EnvironmentUrl = new Uri("https://example.invalid/"),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = kind, ClientId = "client", TenantId = TestTokens.Tenant },
        };

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => connections.ConnectAsync(profile, new D365Tools.Connection.Dataverse.ConnectionRequest(), CancellationToken.None));

        Assert.AreEqual(ConnectionErrorKeys.AuthenticationKindUnsupported, error.Error.Key);
    }

    [TestMethod]
    public async Task Connections_ResolveSecretsOnlyFromTheEnvironment()
    {
        var connections = HostedServices.Connections(TestApp.Environment(new()), NullLogger.Instance);
        var profile = new ConnectionProfile
        {
            Name = "hosted",
            EnvironmentUrl = new Uri("https://example.invalid/"),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings
            {
                Kind = AuthenticationKind.ClientSecret, ClientId = "client", TenantId = TestTokens.Tenant, SecretReference = "keyring:secret",
            },
        };

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => connections.ConnectAsync(profile, new D365Tools.Connection.Dataverse.ConnectionRequest(), CancellationToken.None));

        Assert.AreEqual(ConnectionErrorKeys.SecretSourceUnsupported, error.Error.Key);
    }
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class FlushCountingWriter : StringWriter
{
    public int Flushes { get; private set; }

    public override void Flush()
    {
        Flushes++;
        base.Flush();
    }
}
