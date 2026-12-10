// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Locking;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.ConfigData;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class DataCommandTests
{
    private const string A = "10000000-0000-0000-0000-00000000000a";
    private const string B = "10000000-0000-0000-0000-00000000000b";
    private const string C = "10000000-0000-0000-0000-00000000000c";

    private static readonly DataChange Create = new(DataChangeKind.Create, "acme_setting", A, []);
    private static readonly DataChange Update = new(DataChangeKind.Update, "acme_setting", B, ["acme_value", "statecode"]);
    private static readonly DataChange Deactivate = new(DataChangeKind.Deactivate, "acme_setting", C, []);
    private static readonly DataChange Extra = new(DataChangeKind.Extra, "acme_setting", C, []);

    private static readonly string[] _pipeline =
    [
        "--environment-url", "https://contoso-test.crm4.dynamics.com/", "--tenant", "tenant-1", "--client-id", "client-1", "--federated-token-file", "/run/token",
    ];

    private readonly IConfigDataService _data = Substitute.For<IConfigDataService>();
    private readonly IDataverseConnectionFactory _connections = Substitute.For<IDataverseConnectionFactory>();
    private readonly ILockStoreFactory _locks = Substitute.For<ILockStoreFactory>();
    private readonly InMemoryLockStore _store = new();
    private readonly IOrganizationServiceAsync2 _service = Substitute.For<IOrganizationServiceAsync2>();

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private void Configure(IServiceCollection services)
    {
        services.AddSingleton(_data);
        services.AddSingleton(_connections);
        services.AddSingleton(_locks);
        _locks.Create(_service, Arg.Any<string>()).Returns(_store);
        _connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new DataverseConnection(call.Arg<ConnectionProfile>().Name, new ConnectionCapabilities(EnvironmentType.Dev, true), _service));
    }

    private static async Task<CliHarness> HarnessAsync(string type = "dev")
    {
        var harness = new CliHarness();
        Assert.AreEqual(0, await harness.RunAsync("auth", "profile", "add", "dev", "--url", "https://contoso.crm4.dynamics.com/", "--type", type, "--kind", "deviceCode", "--client-id", "c"));
        harness.Out.GetStringBuilder().Clear();
        return harness;
    }

    private Task<DataverseConnection> ConnectedWith(bool write) =>
        _connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(profile => profile.Name == "dev"),
            Arg.Is<ConnectionRequest>(request => request.Write == write && !request.AllowProductionWrite),
            Arg.Any<CancellationToken>());

    private Task<DataverseConnection> ConnectedToThePipeline(bool write) =>
        _connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(profile =>
                profile.Name == "pipeline"
                && profile.EnvironmentType == EnvironmentType.Prod
                && profile.Authentication == new AuthenticationSettings { Kind = AuthenticationKind.FederatedCredential, TenantId = "tenant-1", ClientId = "client-1", TokenFilePath = "/run/token" }),
            new ConnectionRequest(Write: write, AllowProductionWrite: write),
            Arg.Any<CancellationToken>());

    private void Answer(ImportResult result) =>
        _data.ImportAsync(_service, Arg.Any<ImportRequest>(), Arg.Any<CancellationToken>()).Returns(result);

    [TestMethod]
    public async Task Export_UsesTheDataOptions_AndPrintsTheResult()
    {
        using var harness = await HarnessAsync();
        _data.ExportAsync(_service, new DataSource("cfg.zip", "s.xml", "d.json"), Arg.Any<CancellationToken>())
            .Returns(new ExportResult(true, new Dictionary<string, int> { ["a"] = 2, ["b"] = 3 }));

        var exitCode = await harness.RunAsync(Configure, "data", "export", "--data", "cfg.zip", "--schema", "s.xml", "--deletions", "d.json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("changed data.xml: 5 record(s) in 2 table(s)\n", Normalize(harness.Out.ToString()));
        await ConnectedWith(write: false);
    }

    [TestMethod]
    public async Task Export_Json_HasStableSchema()
    {
        using var harness = await HarnessAsync();
        _data.ExportAsync(_service, new DataSource("configdata"), Arg.Any<CancellationToken>()).Returns(new ExportResult(false, new Dictionary<string, int> { ["a"] = 2 }));

        await harness.RunAsync(Configure, "data", "export", "--json");

        Assert.AreEqual("{\"changed\":false,\"rows\":{\"a\":2}}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Convert_NeedsNoConnection()
    {
        using var harness = new CliHarness();
        _data.Convert(new DataSource("configdata", "s.xml"), "out.zip").Returns(new ExportResult(false, new Dictionary<string, int> { ["a"] = 1 }));

        var exitCode = await harness.RunAsync(Configure, "data", "convert", "--schema", "s.xml", "--out", "out.zip");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("unchanged data.xml: 1 record(s) in 1 table(s)\n", Normalize(harness.Out.ToString()));
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
        Assert.AreEqual(2, await harness.RunAsync(Configure, "data", "convert"), "--out is required");
    }

    [TestMethod]
    [DataRow("export")]
    [DataRow("diff")]
    public async Task Reads_FromNonDev_NeedTheAllowFlag(string command)
    {
        using var harness = await HarnessAsync("prod");
        _data.ExportAsync(_service, Arg.Any<DataSource>(), Arg.Any<CancellationToken>()).Returns(new ExportResult(false, new Dictionary<string, int>()));
        _data.DiffAsync(_service, Arg.Any<DataSource>(), Arg.Any<CancellationToken>()).Returns(new DiffResult([]));

        var refused = await harness.RunAsync(Configure, "data", command);

        Assert.AreEqual(4, refused);
        StringAssert.StartsWith(Normalize(harness.Error.ToString()), "error configdata.guard.environmentNotAllowed: ");
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
        Assert.AreEqual(0, await harness.RunAsync(Configure, "data", command, "--allow-non-dev"));
    }

    [TestMethod]
    public async Task Import_DryRun_PassesTheOptions_AndPrintsThePlan()
    {
        using var harness = await HarnessAsync();
        ImportRequest? seen = null;
        _data.ImportAsync(_service, Arg.Do<ImportRequest>(request => seen = request), Arg.Any<CancellationToken>())
            .Returns(new ImportResult([Create, Update, Deactivate], [Extra], Applied: false, 0));

        var exitCode = await harness.RunAsync(Configure, "data", "import", "--batch-size", "50", "--deletions", "d.json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(new ImportRequest(new DataSource("configdata", null, "d.json"), false, 50), seen);
        Assert.AreEqual(
            $"create acme_setting {A}\n"
            + $"update acme_setting {B} (acme_value, statecode)\n"
            + $"deactivate acme_setting {C}\n"
            + $"extra acme_setting {C}\n"
            + "3 change(s); run with --apply to execute\n"
            + "1 record(s) only in the environment are kept; export them or add them to the deletion list\n",
            Normalize(harness.Out.ToString()));
        await ConnectedWith(write: true);
    }

    [TestMethod]
    public async Task Import_Apply_TakesTheLockWhileWriting()
    {
        using var harness = await HarnessAsync();
        harness.SetVariable(AlmCommands.LockOwnerVariable, "agent-b");
        ImportRequest? seen = null;
        _data.ImportAsync(_service, Arg.Do<ImportRequest>(request => seen = request), Arg.Any<CancellationToken>())
            .Returns(new ImportResult([Create], [], Applied: true, 1));

        var exitCode = await harness.RunAsync(Configure, "data", "import", "--apply", "--lock-owner", "agent-a", "--lock-minutes", "1", "--lock-variable", "acme_Lock");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual($"create acme_setting {A}\n1 change(s) applied in 1 batch(es)\n", Normalize(harness.Out.ToString()));
        Assert.IsTrue(seen!.Apply);
        await using (await seen.AcquireLock!(CancellationToken.None))
        {
            var held = (await _store.ReadAsync(CancellationToken.None))!.State;
            Assert.AreEqual("agent-a", held.Owner);
            Assert.AreEqual(TimeSpan.FromMinutes(1), held.ExpiresOn - held.AcquiredOn);
        }

        Assert.IsNull(await _store.ReadAsync(CancellationToken.None));
        _locks.Received(1).Create(_service, "acme_Lock");
    }

    [TestMethod]
    public async Task Import_Apply_TakesTheOwnerFromTheEnvironment()
    {
        using var harness = await HarnessAsync();
        harness.SetVariable(AlmCommands.LockOwnerVariable, "agent-b");
        ImportRequest? seen = null;
        _data.ImportAsync(_service, Arg.Do<ImportRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new ImportResult([], [], Applied: true, 0));

        await harness.RunAsync(Configure, "data", "import", "--apply");

        Assert.AreEqual("no changes\n", Normalize(harness.Out.ToString()));
        await using (await seen!.AcquireLock!(CancellationToken.None))
        {
            Assert.AreEqual("agent-b", (await _store.ReadAsync(CancellationToken.None))!.State.Owner);
        }

        _locks.Received(1).Create(_service, "dvt_DeploymentLock");
    }

    [TestMethod]
    [DataRow("--lock-minutes", "5")]
    [DataRow("--lock-owner", "a", "--lock-minutes", "0")]
    [DataRow("--lock-owner", " ")]
    public async Task Import_Apply_NeedsALockOwnerAndDuration_BeforeConnecting(params string[] options)
    {
        using var harness = await HarnessAsync();

        var exitCode = await harness.RunAsync(Configure, ["data", "import", "--apply", .. options]);

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(
            "error cli.usage.invalid: Invalid command line: give --lock-owner (or set DVT_LOCK_OWNER) and --lock-minutes of at least 1\n",
            Normalize(harness.Error.ToString()));
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
    }

    [TestMethod]
    [DataRow("test")]
    [DataRow("prod")]
    public async Task Import_WithANonDevProfile_IsRefused(string type)
    {
        using var harness = await HarnessAsync(type);

        var exitCode = await harness.RunAsync(Configure, "data", "import");

        Assert.AreEqual(4, exitCode);
        StringAssert.StartsWith(Normalize(harness.Error.ToString()), "error configdata.guard.environmentNotAllowed: ");
        Assert.AreEqual(0, _data.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Import_Json_HasStableSchema()
    {
        using var harness = await HarnessAsync();
        Answer(new ImportResult([Update], [Extra], Applied: false, 0));

        await harness.RunAsync(Configure, "data", "import", "--json");

        Assert.AreEqual(
            "{\"changes\":[{\"kind\":\"update\",\"table\":\"acme_setting\",\"row\":\"" + B + "\",\"columns\":[\"acme_value\",\"statecode\"]}],"
            + "\"extras\":[{\"kind\":\"extra\",\"table\":\"acme_setting\",\"row\":\"" + C + "\",\"columns\":[]}],\"applied\":false,\"batches\":0}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Import_PipelineMode_UsesAFederatedConnection_AndNoLock()
    {
        using var harness = new CliHarness();
        ImportRequest? seen = null;
        _data.ImportAsync(_service, Arg.Do<ImportRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new ImportResult([], [], Applied: true, 0));

        var exitCode = await harness.RunAsync(Configure, ["data", "import", "--apply", "--data", "cfg", .. _pipeline]);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(new ImportRequest(new DataSource("cfg"), true, 200), seen);
        await ConnectedToThePipeline(write: true);
    }

    [TestMethod]
    [DataRow("--profile", "dev")]
    [DataRow("--lock-owner", "a")]
    [DataRow("--lock-minutes", "3")]
    [DataRow("--lock-variable", "v")]
    public async Task Import_PipelineMode_RefusesProfileAndLockOptions(params string[] options)
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(Configure, ["data", "import", .. _pipeline, .. options]);

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(
            "error cli.usage.invalid: Invalid command line: --profile, --allow-non-dev and lock options do not apply in pipeline mode\n",
            Normalize(harness.Error.ToString()));
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
    }

    [TestMethod]
    public async Task Diff_ExitsWithOne_OnDifferences()
    {
        using var harness = await HarnessAsync();
        _data.DiffAsync(_service, new DataSource("configdata"), Arg.Any<CancellationToken>()).Returns(new DiffResult([Update, Extra]));

        var exitCode = await harness.RunAsync(Configure, "data", "diff");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(
            $"update acme_setting {B} (acme_value, statecode)\nextra acme_setting {C}\n2 difference(s) between the repository and the environment\n",
            Normalize(harness.Out.ToString()));
        await ConnectedWith(write: false);
    }

    [TestMethod]
    public async Task Diff_ExitsWithZero_WithoutDifferences()
    {
        using var harness = await HarnessAsync();
        _data.DiffAsync(_service, new DataSource("configdata"), Arg.Any<CancellationToken>()).Returns(new DiffResult([]));

        Assert.AreEqual(0, await harness.RunAsync(Configure, "data", "diff"));
        Assert.AreEqual("no differences\n", Normalize(harness.Out.ToString()));
        harness.Out.GetStringBuilder().Clear();
        Assert.AreEqual(0, await harness.RunAsync(Configure, "data", "diff", "--json"));
        Assert.AreEqual("{\"different\":false,\"differences\":[]}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Diff_PipelineMode_UsesAFederatedConnection()
    {
        using var harness = new CliHarness();
        _data.DiffAsync(_service, new DataSource("configdata"), Arg.Any<CancellationToken>()).Returns(new DiffResult([]));

        Assert.AreEqual(0, await harness.RunAsync(Configure, ["data", "diff", .. _pipeline]));
        await ConnectedToThePipeline(write: false);
        Assert.AreEqual(2, await harness.RunAsync(Configure, ["data", "diff", "--allow-non-dev", .. _pipeline]));
    }
}
