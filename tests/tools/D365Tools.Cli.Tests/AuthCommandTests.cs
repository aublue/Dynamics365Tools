// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.Connection;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using NSubstitute;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class AuthCommandTests
{
    private static readonly Guid _userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _unitId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid _organizationId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly ITokenProviderFactory _tokens = Substitute.For<ITokenProviderFactory>();
    private readonly ITokenProvider _provider = Substitute.For<ITokenProvider>();
    private readonly IDataverseConnectionFactory _connections = Substitute.For<IDataverseConnectionFactory>();
    private readonly IOrganizationServiceAsync2 _service = Substitute.For<IOrganizationServiceAsync2>();

    private void Configure(IServiceCollection services)
    {
        services.AddSingleton(_tokens);
        services.AddSingleton(_connections);
    }

    private static async Task AddProfileAsync(CliHarness harness, string name = "dev", string type = "dev")
    {
        var exitCode = await harness.RunAsync(
            "auth", "profile", "add", name, "--url", "https://contoso.crm4.dynamics.com/org", "--type", type, "--kind", "deviceCode", "--client-id", "c");
        Assert.AreEqual(0, exitCode);
        harness.Out.GetStringBuilder().Clear();
    }

    private void ConnectionReturnsService() =>
        _connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new DataverseConnection(
                call.Arg<ConnectionProfile>().Name,
                new ConnectionCapabilities(EnvironmentType.Dev, false),
                _service));

    private void ServiceAnswersWhoAmI() =>
        _service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .Returns(new WhoAmIResponse
            {
                Results = new ParameterCollection { { "UserId", _userId }, { "BusinessUnitId", _unitId }, { "OrganizationId", _organizationId } },
            });

    [TestMethod]
    public async Task Login_AcquiresTokenForTheEnvironmentScope_AndIsQuiet()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        _tokens.CreateAsync(Arg.Is<ConnectionProfile>(p => p.Name == "dev"), Arg.Any<CancellationToken>()).Returns(_provider);
        _provider.GetTokenAsync(Arg.Any<System.Collections.Generic.IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new AccessToken("secret-token-value", DateTimeOffset.UnixEpoch));

        var exitCode = await harness.RunAsync(Configure, "auth", "login", "dev");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        Assert.AreEqual(string.Empty, harness.Error.ToString());
        await _provider.Received(1).GetTokenAsync(
            Arg.Is<System.Collections.Generic.IReadOnlyCollection<string>>(scopes => scopes.Count == 1 && scopes.Contains("https://contoso.crm4.dynamics.com/.default")),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Login_Json_ReportsExpiryButNeverTheToken()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        _tokens.CreateAsync(Arg.Any<ConnectionProfile>(), Arg.Any<CancellationToken>()).Returns(_provider);
        _provider.GetTokenAsync(Arg.Any<System.Collections.Generic.IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new AccessToken("secret-token-value", DateTimeOffset.UnixEpoch));

        var exitCode = await harness.RunAsync(Configure, "auth", "login", "dev", "--json", "--verbose");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("{\"profile\":\"dev\",\"expiresOn\":\"1970-01-01T00:00:00+00:00\"}", harness.Out.ToString().TrimEnd());
        Assert.AreEqual(
            "Signed in with profile dev; the token expires 1970-01-01T00:00:00.0000000+00:00.\n",
            harness.Error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.IsFalse(harness.Out.ToString().Contains("secret-token-value", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Login_AuthenticationFailure_IsExitCode3()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        _tokens.CreateAsync(Arg.Any<ConnectionProfile>(), Arg.Any<CancellationToken>())
            .Returns<ITokenProvider>(_ => throw new D365Exception(ConnectionErrorKeys.AuthenticationFailed, new TranslationArgument("reason", "invalid_client")));

        var exitCode = await harness.RunAsync(Configure, "auth", "login", "dev");

        Assert.AreEqual(3, exitCode);
        Assert.AreEqual("error connection.authentication.failed: Sign-in failed (invalid_client).\n", harness.Error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Login_UnknownProfile_IsExitCode1()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(Configure, "auth", "login", "nope");

        Assert.AreEqual(1, exitCode);
        await _tokens.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [TestMethod]
    public async Task WhoAmI_PrintsIds()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        ConnectionReturnsService();
        ServiceAnswersWhoAmI();

        var exitCode = await harness.RunAsync(Configure, "auth", "whoami", "dev");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "user-id:            11111111-1111-1111-1111-111111111111\n"
            + "business-unit-id:   22222222-2222-2222-2222-222222222222\n"
            + "organization-id:    33333333-3333-3333-3333-333333333333\n",
            harness.Out.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        await _connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(p => p.Name == "dev"),
            Arg.Is<ConnectionRequest>(request => !request.Write && !request.AllowProductionWrite),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task WhoAmI_Json_HasStableSchema()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        ConnectionReturnsService();
        ServiceAnswersWhoAmI();

        await harness.RunAsync(Configure, "auth", "whoami", "dev", "--json", "--verbose");

        Assert.AreEqual(
            "{\"profile\":\"dev\",\"userId\":\"11111111-1111-1111-1111-111111111111\",\"businessUnitId\":\"22222222-2222-2222-2222-222222222222\","
            + "\"organizationId\":\"33333333-3333-3333-3333-333333333333\"}",
            harness.Out.ToString().TrimEnd());
        Assert.AreEqual("Connected to contoso.crm4.dynamics.com.\n", harness.Error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task WhoAmI_ConnectionFailure_IsWrappedAndCauseOnlyShownWhenVerbose()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        ConnectionReturnsService();
        _service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>())
            .Returns<OrganizationResponse>(_ => throw new InvalidOperationException("Bearer eyJhbGciOi.eyJzdWIiOiIxIn0.c2ln failed"));

        var quiet = await harness.RunAsync(Configure, "auth", "whoami", "dev");
        var quietError = harness.Error.ToString();
        harness.Error.GetStringBuilder().Clear();
        var verbose = await harness.RunAsync(Configure, "auth", "whoami", "dev", "--verbose");

        Assert.AreEqual(1, quiet);
        Assert.AreEqual(1, verbose);
        Assert.AreEqual("error connection.dataverse.connectFailed: Cannot connect to the Dataverse environment contoso.crm4.dynamics.com.\n", quietError.Replace("\r\n", "\n", StringComparison.Ordinal));
        StringAssert.Contains(harness.Error.ToString(), "  caused by System.InvalidOperationException: Bearer [redacted] failed", StringComparison.Ordinal);
        Assert.IsFalse(harness.Error.ToString().Contains("eyJ", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task WhoAmI_KnownErrors_PassThroughWithTheirExitCode()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        _connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns<DataverseConnection>(_ => throw new D365Exception(ConnectionErrorKeys.ProductionWriteNotAllowed, new TranslationArgument("name", "dev")));

        var exitCode = await harness.RunAsync(Configure, "auth", "whoami", "dev");

        Assert.AreEqual(4, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error connection.guard.productionWriteNotAllowed: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task WhoAmI_Cancelled_IsReportedAsCancelled()
    {
        using var harness = new CliHarness();
        await AddProfileAsync(harness);
        _connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns<DataverseConnection>(_ => throw new OperationCanceledException());

        var exitCode = await harness.RunAsync(Configure, "auth", "whoami", "dev");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("error cli.cancelled: The command was cancelled.\n", harness.Error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
