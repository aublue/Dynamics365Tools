// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tests.Profiles;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Dataverse;

[TestClass]
public sealed class DataverseConnectionTests
{
    private readonly ITokenProviderFactory _tokenProviders = Substitute.For<ITokenProviderFactory>();
    private readonly ITokenProvider _tokens = Substitute.For<ITokenProvider>();
    private readonly IServiceClientBuilder _clients = Substitute.For<IServiceClientBuilder>();
    private readonly IOrganizationServiceAsync2 _service = Substitute.For<IOrganizationServiceAsync2, IDisposable>();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(EnvironmentType.Dev, false, false, false)]
    [DataRow(EnvironmentType.Dev, true, false, true)]
    [DataRow(EnvironmentType.Test, true, false, true)]
    [DataRow(EnvironmentType.Prod, false, false, false)]
    [DataRow(EnvironmentType.Prod, true, true, true)]
    [DataRow(EnvironmentType.Build, false, true, false)]
    public void Resolve_GrantsRequestedAccess(EnvironmentType type, bool write, bool allowProduction, bool canWrite)
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("p") with { EnvironmentType = type };

        var capabilities = ConnectionCapabilities.Resolve(profile, new ConnectionRequest(write, allowProduction));

        Assert.AreEqual(new ConnectionCapabilities(type, canWrite), capabilities);
        Assert.AreEqual(type == EnvironmentType.Prod, capabilities.IsProduction);
    }

    [TestMethod]
    public void Resolve_ProductionWriteWithoutAllowFlag_Throws()
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("live") with { EnvironmentType = EnvironmentType.Prod };

        var exception = Assert.ThrowsExactly<D365Exception>(() => ConnectionCapabilities.Resolve(profile, new ConnectionRequest(Write: true)));

        Assert.AreEqual(ConnectionErrorKeys.ProductionWriteNotAllowed, exception.Error.Key);
        Assert.AreEqual("live", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public void Resolve_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ConnectionCapabilities.Resolve(null!, ConnectionRequest.ReadOnly));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConnectionCapabilities.Resolve(JsonFileConnectionProfileStoreTests.Profile("p"), null!));
    }

    [TestMethod]
    public void ReadOnly_IsDefaultRequest()
    {
        Assert.AreEqual(new ConnectionRequest(false, false), ConnectionRequest.ReadOnly);
    }

    [TestMethod]
    public async Task Connect_BuildsClientWithTokenCallbackForEnvironmentScope()
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("dev") with { EnvironmentUrl = new Uri("https://contoso.crm4.dynamics.com/main.aspx") };
        _tokenProviders.CreateAsync(profile, TestContext.CancellationToken).Returns(_tokens);
        _tokens.GetTokenAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new AccessToken("bearer-value", DateTimeOffset.UtcNow.AddHours(1)));
        Func<string, Task<string>>? callback = null;
        _clients.Build(profile.EnvironmentUrl, Arg.Do<Func<string, Task<string>>>(c => callback = c)).Returns(_service);

        using var connection = await Factory().ConnectAsync(profile, new ConnectionRequest(Write: true), TestContext.CancellationToken);

        Assert.AreSame(_service, connection.Service);
        Assert.AreEqual("dev", connection.ProfileName);
        Assert.AreEqual(new ConnectionCapabilities(EnvironmentType.Dev, CanWrite: true), connection.Capabilities);
        Assert.AreEqual("bearer-value", await callback!("https://contoso.crm4.dynamics.com/"));
        await _tokens.Received(1).GetTokenAsync(
            Arg.Is<IReadOnlyCollection<string>>(scopes => scopes.SequenceEqual(new[] { "https://contoso.crm4.dynamics.com/.default" })),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Connect_GuardRefuses_DoesNotSignIn()
    {
        var profile = JsonFileConnectionProfileStoreTests.Profile("live") with { EnvironmentType = EnvironmentType.Prod };

        await Assert.ThrowsExactlyAsync<D365Exception>(() => Factory().ConnectAsync(profile, new ConnectionRequest(Write: true), TestContext.CancellationToken));

        await _tokenProviders.DidNotReceiveWithAnyArgs().CreateAsync(null!, default);
    }

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        var capabilities = new ConnectionCapabilities(EnvironmentType.Dev, false);
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnectionFactory(null!, _clients));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnectionFactory(_tokenProviders, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnection(null!, capabilities, _service));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnection("p", null!, _service));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DataverseConnection("p", capabilities, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ServiceClientBuilder(null!));
    }

    [TestMethod]
    public void Dispose_DisposesDisposableService()
    {
        var connection = new DataverseConnection("p", new ConnectionCapabilities(EnvironmentType.Dev, false), _service);

        connection.Dispose();

        ((IDisposable)_service).Received(1).Dispose();
    }

    [TestMethod]
    public void Dispose_NonDisposableService_DoesNothing()
    {
        var connection = new DataverseConnection("p", new ConnectionCapabilities(EnvironmentType.Dev, false), Substitute.For<IOrganizationServiceAsync2>());

        connection.Dispose();
    }

    [TestMethod]
    public void ServiceClientBuilder_TokenCallbackFails_ThrowsConnectFailedAndLogsRedacted()
    {
        var logger = new RecordingLogger();
        var builder = new ServiceClientBuilder(logger);

        var exception = Assert.ThrowsExactly<D365Exception>(
            () => builder.Build(new Uri("https://contoso.crm.dynamics.invalid/"), _ => throw new InvalidOperationException("access_token=leaked")));

        Assert.AreEqual(ConnectionErrorKeys.DataverseConnectFailed, exception.Error.Key);
        Assert.AreEqual("contoso.crm.dynamics.invalid", exception.Error.Arguments.Single().Value);
        Assert.IsTrue(logger.Entries.All(entry => !entry.Message.Contains("leaked", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ServiceClientBuilder_NullUrl_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ServiceClientBuilder(NullLogger.Instance).Build(null!, _ => Task.FromResult("t")));
    }

    private DataverseConnectionFactory Factory() => new(_tokenProviders, _clients);
}
