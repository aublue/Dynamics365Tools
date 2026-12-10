// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Diff;
using D365Tools.Alm.Export;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Push;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class AlmCommandTests
{
    private static readonly Guid _id = Guid.Parse("12345678-0000-0000-0000-000000000000");
    private static readonly DateTimeOffset _at = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly IAlmService _alm = Substitute.For<IAlmService>();
    private readonly IDataverseConnectionFactory _connections = Substitute.For<IDataverseConnectionFactory>();
    private readonly IOrganizationServiceAsync2 _service = Substitute.For<IOrganizationServiceAsync2>();

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private void Configure(IServiceCollection services)
    {
        services.AddSingleton(_alm);
        services.AddSingleton(_connections);
        _connections.ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new DataverseConnection(call.Arg<ConnectionProfile>().Name, new ConnectionCapabilities(EnvironmentType.Dev, true), _service));
    }

    private static async Task<CliHarness> HarnessAsync(string type = "dev")
    {
        var harness = new CliHarness();
        var exitCode = await harness.RunAsync("auth", "profile", "add", "dev", "--url", "https://contoso.crm4.dynamics.com/", "--type", type, "--kind", "deviceCode", "--client-id", "c");
        Assert.AreEqual(0, exitCode);
        harness.Out.GetStringBuilder().Clear();
        return harness;
    }

    private Task<DataverseConnection> ConnectedWith(bool write) =>
        _connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(profile => profile.Name == "dev"),
            Arg.Is<ConnectionRequest>(request => request.Write == write && !request.AllowProductionWrite),
            Arg.Any<CancellationToken>());

    private static ExportResult Exported() =>
        new("acme_dev", new FolderDiff(["Other/a.xml"], ["Other/Solution.xml"], ["WebResources/x.js.data.xml"]), 2, ["WebResources/acme_/a.js"]);

    [TestMethod]
    public async Task Export_PassesTheRequest_AndPrintsTheDiffSummary()
    {
        using var harness = await HarnessAsync();
        ExportRequest? seen = null;
        _alm.ExportAsync(_service, Arg.Do<ExportRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(Exported());

        var exitCode = await harness.RunAsync(Configure, "solution", "export", "acme_dev", "--out", "solutions/acme_dev", "--plugin-assembly", "Acme.Plugins=bin/Acme.Plugins.dll", "--webresources", "dist", "--source", "backend", "--source", "frontend");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "added   Other/a.xml\nchanged Other/Solution.xml\nremoved WebResources/x.js.data.xml\nacme_dev: 1 added, 1 changed, 1 removed\n",
            Normalize(harness.Out.ToString()));
        Assert.AreEqual("acme_dev", seen!.SolutionName);
        Assert.AreEqual("solutions/acme_dev", seen.OutputFolder);
        CollectionAssert.AreEqual(new[] { new D365Tools.Solutions.PluginAssemblyInput("Acme.Plugins", "bin/Acme.Plugins.dll") }, seen.Artifacts.PluginAssemblies.ToArray());
        Assert.AreEqual("dist", seen.Artifacts.WebResourcesFolder);
        CollectionAssert.AreEqual(new[] { "backend", "frontend" }, seen.SourceFolders.ToArray());
        await ConnectedWith(write: false);
    }

    [TestMethod]
    public async Task Export_Json_HasStableSchema()
    {
        using var harness = await HarnessAsync();
        _alm.ExportAsync(_service, Arg.Any<ExportRequest>(), Arg.Any<CancellationToken>()).Returns(Exported());

        await harness.RunAsync(Configure, "solution", "export", "acme_dev", "--out", "o", "--json");

        Assert.AreEqual(
            "{\"solution\":\"acme_dev\",\"added\":[\"Other/a.xml\"],\"changed\":[\"Other/Solution.xml\"],\"removed\":[\"WebResources/x.js.data.xml\"],\"normalizedFiles\":2,\"detachedBinaries\":[\"WebResources/acme_/a.js\"]}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    [DataRow("test")]
    [DataRow("prod")]
    public async Task Export_FromNonDev_IsRefusedWithoutTheAllowFlag(string type)
    {
        using var harness = await HarnessAsync(type);

        var refused = await harness.RunAsync(Configure, "solution", "export", "acme_dev", "--out", "o");

        Assert.AreEqual(4, refused);
        StringAssert.StartsWith(Normalize(harness.Error.ToString()), "error alm.guard.environmentNotAllowed: ");
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
        _alm.ExportAsync(_service, Arg.Any<ExportRequest>(), Arg.Any<CancellationToken>()).Returns(Exported());
        Assert.AreEqual(0, await harness.RunAsync(Configure, "solution", "export", "acme_dev", "--out", "o", "--allow-non-dev"));
    }

    [TestMethod]
    public async Task Deploy_PassesFolderArtifactsAndLock_AndIsQuiet()
    {
        using var harness = await HarnessAsync();
        DeployRequest? seen = null;
        _alm.DeployAsync(_service, Arg.Do<DeployRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new DeployResult("acme_dev", _id, 1));

        var exitCode = await harness.RunAsync(Configure, "solution", "deploy", "solutions/acme_dev", "--lock-owner", "agent-a", "--lock-minutes", "7", "--lock-variable", "acme_Lock", "--webresources", "dist");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        Assert.AreEqual("solutions/acme_dev", seen!.SolutionFolder);
        Assert.AreEqual("dist", seen.Artifacts.WebResourcesFolder);
        Assert.AreEqual(0, seen.Artifacts.PluginAssemblies.Count);
        Assert.AreEqual(new LockRequest("agent-a", TimeSpan.FromMinutes(7), "acme_Lock"), seen.Lock);
        await ConnectedWith(write: true);
    }

    [TestMethod]
    public async Task Deploy_Json_AndLockDefaultsFromTheEnvironment()
    {
        using var harness = await HarnessAsync();
        harness.SetVariable("DVT_LOCK_OWNER", "pipeline-7");
        DeployRequest? seen = null;
        _alm.DeployAsync(_service, Arg.Do<DeployRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new DeployResult("acme_dev", _id, 1));

        await harness.RunAsync(Configure, "solution", "deploy", "s", "--json");

        Assert.AreEqual("{\"solutionName\":\"acme_dev\",\"asyncOperationId\":\"12345678-0000-0000-0000-000000000000\",\"mappedFiles\":1}", harness.Out.ToString().TrimEnd());
        Assert.AreEqual(new LockRequest("pipeline-7", TimeSpan.FromMinutes(15), "dvt_DeploymentLock"), seen!.Lock);
    }

    [TestMethod]
    public async Task Deploy_OptionWins_OverTheEnvironmentOwner()
    {
        using var harness = await HarnessAsync();
        harness.SetVariable("DVT_LOCK_OWNER", "pipeline-7");
        DeployRequest? seen = null;
        _alm.DeployAsync(_service, Arg.Do<DeployRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new DeployResult("acme_dev", _id, 1));

        await harness.RunAsync(Configure, "solution", "deploy", "s", "--lock-owner", "agent-a");

        Assert.AreEqual("agent-a", seen!.Lock.Owner);
    }

    [TestMethod]
    [DataRow(new[] { "solution", "deploy", "s" }, "give --lock-owner or set DVT_LOCK_OWNER")]
    [DataRow(new[] { "solution", "deploy", "s", "--lock-owner", " " }, "give --lock-owner or set DVT_LOCK_OWNER")]
    [DataRow(new[] { "solution", "deploy", "s", "--lock-owner", "a", "--lock-minutes", "0" }, "--lock-minutes must be at least 1")]
    [DataRow(new[] { "push", "web", "--webresources", "d" }, "give --lock-owner or set DVT_LOCK_OWNER")]
    [DataRow(new[] { "push", "plugin", "--manifest", "m", "--assembly", "a", "--apply" }, "give --lock-owner or set DVT_LOCK_OWNER")]
    public async Task LockOptions_AreValidated(string[] args, string reason)
    {
        using var harness = await HarnessAsync();

        var exitCode = await harness.RunAsync(Configure, args);

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual("error cli.usage.invalid: Invalid command line: " + reason + "\n", Normalize(harness.Error.ToString()));
        Assert.AreEqual(0, _alm.ReceivedCalls().Count());
    }

    private static readonly string[] _pipeline =
    [
        "solution", "deploy", "out/Main_managed.zip", "--environment-url", "https://contoso-test.crm4.dynamics.com/", "--tenant", "tenant-1", "--client-id", "client-1",
        "--federated-token-file", "/run/token",
    ];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Deploy_PipelineMode_ImportsTheManagedZip_WithAFederatedProductionGuardedConnection(bool stageAndUpgrade)
    {
        using var harness = new CliHarness();
        ManagedDeployRequest? seen = null;
        _alm.DeployManagedAsync(_service, Arg.Do<ManagedDeployRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(new DeployResult("Main", _id, 0));
        string[] args = stageAndUpgrade ? [.. _pipeline, "--stage-and-upgrade"] : _pipeline;

        var exitCode = await harness.RunAsync(Configure, args);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        Assert.AreEqual(new ManagedDeployRequest("out/Main_managed.zip", stageAndUpgrade), seen);
        await _connections.Received(1).ConnectAsync(
            Arg.Is<ConnectionProfile>(profile =>
                profile.Name == "pipeline"
                && profile.EnvironmentUrl == new Uri("https://contoso-test.crm4.dynamics.com/")
                && profile.EnvironmentType == EnvironmentType.Prod
                && profile.Authentication == new AuthenticationSettings { Kind = AuthenticationKind.FederatedCredential, TenantId = "tenant-1", ClientId = "client-1", TokenFilePath = "/run/token" }),
            new ConnectionRequest(Write: true, AllowProductionWrite: true),
            Arg.Any<CancellationToken>());
        await _alm.DidNotReceiveWithAnyArgs().DeployAsync(default!, default!, default);
    }

    [TestMethod]
    public async Task Deploy_PipelineMode_Json_ReportsTheImport()
    {
        using var harness = new CliHarness();
        _alm.DeployManagedAsync(_service, Arg.Any<ManagedDeployRequest>(), Arg.Any<CancellationToken>()).Returns(new DeployResult("Main", _id, 0));

        Assert.AreEqual(0, await harness.RunAsync(Configure, [.. _pipeline, "--stage-and-upgrade", "--json"]));
        Assert.AreEqual("{\"solutionName\":\"Main\",\"asyncOperationId\":\"12345678-0000-0000-0000-000000000000\",\"mappedFiles\":0}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    [DataRow("--environment-url", "pipeline deployment needs --environment-url, --tenant, --client-id and --federated-token-file")]
    [DataRow("--tenant", "pipeline deployment needs --environment-url, --tenant, --client-id and --federated-token-file")]
    [DataRow("--client-id", "pipeline deployment needs --environment-url, --tenant, --client-id and --federated-token-file")]
    [DataRow("--federated-token-file", "pipeline deployment needs --environment-url, --tenant, --client-id and --federated-token-file")]
    public async Task Deploy_PipelineMode_NeedsEveryOption(string left, string reason)
    {
        using var harness = new CliHarness();
        var index = Array.IndexOf(_pipeline, left);
        string[] args = [.. _pipeline[..index], .. _pipeline[(index + 2)..]];

        Assert.AreEqual(2, await harness.RunAsync(Configure, args));
        Assert.AreEqual("error cli.usage.invalid: Invalid command line: " + reason + "\n", Normalize(harness.Error.ToString()));
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
    }

    [TestMethod]
    [DataRow("--stage-and-upgrade")]
    [DataRow("--tenant", "t")]
    [DataRow("--client-id", "c")]
    [DataRow("--federated-token-file", "f")]
    [DataRow("--environment-url", "https://a.crm4.dynamics.com")]
    [DataRow("--tenant", " ")]
    public async Task Deploy_AnyPipelineOption_SwitchesToPipelineMode(params string[] options)
    {
        using var harness = new CliHarness();

        Assert.AreEqual(2, await harness.RunAsync(Configure, ["solution", "deploy", "x.zip", .. options]));
        StringAssert.Contains(harness.Error.ToString(), "pipeline deployment needs", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("http://contoso.crm4.dynamics.com/")]
    [DataRow("contoso.crm4.dynamics.com")]
    public async Task Deploy_PipelineMode_NeedsAnAbsoluteHttpsUrl(string url)
    {
        using var harness = new CliHarness();
        var args = _pipeline.ToArray();
        args[Array.IndexOf(args, "--environment-url") + 1] = url;

        Assert.AreEqual(2, await harness.RunAsync(Configure, args));
        Assert.AreEqual("error cli.usage.invalid: Invalid command line: --environment-url must be an absolute https URL\n", Normalize(harness.Error.ToString()));
    }

    [TestMethod]
    [DataRow("--profile", "dev")]
    [DataRow("--plugin-assembly", "a=b")]
    [DataRow("--webresources", "dist")]
    [DataRow("--lock-owner", "a")]
    [DataRow("--lock-minutes", "5")]
    [DataRow("--lock-variable", "v")]
    public async Task Deploy_PipelineMode_RefusesDevOptions(string option, string value)
    {
        using var harness = new CliHarness();

        Assert.AreEqual(2, await harness.RunAsync(Configure, [.. _pipeline, option, value]));
        Assert.AreEqual(
            "error cli.usage.invalid: Invalid command line: --profile, build output and lock options do not apply to a pipeline deployment\n",
            Normalize(harness.Error.ToString()));
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
    }

    [TestMethod]
    public async Task Deploy_LockMinutesOfOne_IsAccepted()
    {
        using var harness = await HarnessAsync();
        _alm.DeployAsync(_service, Arg.Any<DeployRequest>(), Arg.Any<CancellationToken>()).Returns(new DeployResult("acme_dev", _id, 1));

        Assert.AreEqual(0, await harness.RunAsync(Configure, "solution", "deploy", "s", "--lock-owner", "a", "--lock-minutes", "1"));
    }

    [TestMethod]
    [DataRow("test", new[] { "solution", "deploy", "s", "--lock-owner", "a" })]
    [DataRow("prod", new[] { "push", "web", "--webresources", "d", "--lock-owner", "a" })]
    [DataRow("build", new[] { "push", "plugin", "--manifest", "m", "--assembly", "a" })]
    [DataRow("prod", new[] { "lock", "status" })]
    public async Task WritingCommands_RefuseNonDevProfiles(string type, string[] args)
    {
        using var harness = await HarnessAsync(type);

        var exitCode = await harness.RunAsync(Configure, args);

        Assert.AreEqual(4, exitCode);
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
    }

    [TestMethod]
    public async Task PushWeb_DryRun_ListsChangedWebResources_WithoutALockOwner()
    {
        using var harness = await HarnessAsync();
        WebPushRequest? seen = null;
        _alm.PushWebAsync(_service, Arg.Do<WebPushRequest>(request => seen = request), Arg.Any<CancellationToken>())
            .Returns(new WebPushResult([new WebResourceState("acme_/a.js", "1", "2"), new WebResourceState("acme_/b.js", "1", "1")], false));

        var exitCode = await harness.RunAsync(Configure, "push", "web", "--webresources", "dist", "--dry-run");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("would upload acme_/a.js\n", Normalize(harness.Out.ToString()));
        Assert.AreEqual(new WebPushRequest("dist", new LockRequest("(dry run)", TimeSpan.FromMinutes(15), "dvt_DeploymentLock"), true), seen);
        await ConnectedWith(write: true);
    }

    [TestMethod]
    public async Task PushWeb_DryRun_UsesTheEnvironmentOwner_WhenSet()
    {
        using var harness = await HarnessAsync();
        harness.SetVariable("DVT_LOCK_OWNER", "pipeline-7");
        WebPushRequest? seen = null;
        _alm.PushWebAsync(_service, Arg.Do<WebPushRequest>(request => seen = request), Arg.Any<CancellationToken>())
            .Returns(new WebPushResult([], false));

        await harness.RunAsync(Configure, "push", "web", "--webresources", "dist", "--dry-run");

        Assert.AreEqual("pipeline-7", seen!.Lock.Owner);
    }

    [TestMethod]
    public async Task PushWeb_Apply_IsQuiet_AndJsonHasStableSchema()
    {
        using var harness = await HarnessAsync();
        WebPushRequest? seen = null;
        _alm.PushWebAsync(_service, Arg.Do<WebPushRequest>(request => seen = request), Arg.Any<CancellationToken>())
            .Returns(new WebPushResult([new WebResourceState("acme_/a.js", "1", "2")], true));

        await harness.RunAsync(Configure, "push", "web", "--webresources", "dist", "--lock-owner", "a");
        var quiet = harness.Out.ToString();
        await harness.RunAsync(Configure, "push", "web", "--webresources", "dist", "--lock-owner", "a", "--json");

        Assert.AreEqual(string.Empty, quiet);
        Assert.IsFalse(seen!.DryRun);
        Assert.AreEqual("a", seen.Lock.Owner);
        Assert.AreEqual("{\"changed\":[\"acme_/a.js\"],\"total\":1,\"applied\":true}", harness.Out.ToString().TrimEnd());
    }

    private static PluginPushResult Plan(bool applied) =>
        new(
            "Acme.Plugins",
            [new PlanItem(PlanAction.Create, "step", _id, "Account: create", []), new PlanItem(PlanAction.Update, "image", _id, "PreImage", ["attributes"])],
            applied);

    [TestMethod]
    public async Task PushPlugin_DryRun_PrintsThePlan()
    {
        using var harness = await HarnessAsync();
        PluginPushRequest? seen = null;
        _alm.PushPluginAsync(_service, Arg.Do<PluginPushRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(Plan(applied: false));

        var exitCode = await harness.RunAsync(Configure, "push", "plugin", "--manifest", "registration.json", "--assembly", "Acme.Plugins.dll");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "create step Account: create (12345678-0000-0000-0000-000000000000)\n"
            + "update image PreImage (12345678-0000-0000-0000-000000000000): attributes\n"
            + "2 change(s); run with --apply to execute\n",
            Normalize(harness.Out.ToString()));
        Assert.AreEqual(new PluginPushRequest("registration.json", "Acme.Plugins.dll", new LockRequest("(dry run)", TimeSpan.FromMinutes(15), "dvt_DeploymentLock"), false), seen);
    }

    [TestMethod]
    public async Task PushPlugin_DryRun_ListsTheDeletionsAndSaysNothingIsDeletedWithoutApply()
    {
        using var harness = await HarnessAsync();
        _alm.PushPluginAsync(_service, Arg.Any<PluginPushRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PluginPushResult("Acme.Plugins", [new PlanItem(PlanAction.Delete, "step", _id, "Stray", [])], false));

        await harness.RunAsync(Configure, "push", "plugin", "--manifest", "m", "--assembly", "a");

        Assert.AreEqual(
            "delete step Stray (12345678-0000-0000-0000-000000000000)\n"
            + "1 deletion(s) planned; nothing is deleted without --apply\n"
            + "1 change(s); run with --apply to execute\n",
            Normalize(harness.Out.ToString()));
    }

    [TestMethod]
    public async Task Deploy_PipelineMode_UnmanagedZip_FailsBeforeAnyConnection()
    {
        using var harness = new CliHarness();
        _alm.RequireManagedZip("out/Main_managed.zip").Throws(new D365Exception(AlmErrorKeys.NotManaged, new TranslationArgument("path", "out/Main_managed.zip")));

        var exitCode = await harness.RunAsync(Configure, _pipeline);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "alm.");
        await _connections.DidNotReceiveWithAnyArgs().ConnectAsync(default!, default!, default);
        await _alm.DidNotReceiveWithAnyArgs().DeployManagedAsync(default!, default!, default);
    }

    [TestMethod]
    public async Task PushPlugin_DryRun_UpToDate()
    {
        using var harness = await HarnessAsync();
        _alm.PushPluginAsync(_service, Arg.Any<PluginPushRequest>(), Arg.Any<CancellationToken>()).Returns(new PluginPushResult("Acme.Plugins", [], false));

        await harness.RunAsync(Configure, "push", "plugin", "--manifest", "m", "--assembly", "a");

        Assert.AreEqual("registration is up to date\n", Normalize(harness.Out.ToString()));
    }

    [TestMethod]
    public async Task PushPlugin_Apply_IsQuiet_AndJsonListsThePlan()
    {
        using var harness = await HarnessAsync();
        PluginPushRequest? seen = null;
        _alm.PushPluginAsync(_service, Arg.Do<PluginPushRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(Plan(applied: true));

        await harness.RunAsync(Configure, "push", "plugin", "--manifest", "m", "--assembly", "a", "--apply", "--lock-owner", "agent-a");
        var quiet = harness.Out.ToString();
        await harness.RunAsync(Configure, "push", "plugin", "--manifest", "m", "--assembly", "a", "--apply", "--lock-owner", "agent-a", "--json");

        Assert.AreEqual(string.Empty, quiet);
        Assert.IsTrue(seen!.Apply);
        Assert.AreEqual("agent-a", seen.Lock.Owner);
        Assert.AreEqual(
            "{\"assembly\":\"Acme.Plugins\",\"plan\":[{\"action\":\"create\",\"kind\":\"step\",\"id\":\"12345678-0000-0000-0000-000000000000\",\"name\":\"Account: create\",\"fields\":[]},"
            + "{\"action\":\"update\",\"kind\":\"image\",\"id\":\"12345678-0000-0000-0000-000000000000\",\"name\":\"PreImage\",\"fields\":[\"attributes\"]}],\"applied\":true}",
            harness.Out.ToString().TrimEnd());
    }

    private static EnvDiffResult Differences() =>
        new(
            "acme_dev",
            new FolderDiff(["a.xml"], ["b.xml"], ["c.xml"]),
            [new PlanItem(PlanAction.Delete, "step", _id, "Stray", [])],
            ["acme_/a.js"]);

    [TestMethod]
    public async Task EnvDiff_Differences_AreListed_AndExitCode1()
    {
        using var harness = await HarnessAsync();
        EnvDiffRequest? seen = null;
        _alm.DiffAsync(_service, Arg.Do<EnvDiffRequest>(request => seen = request), Arg.Any<CancellationToken>()).Returns(Differences());

        var exitCode = await harness.RunAsync(Configure, "env", "diff", "--solution-folder", "solutions/acme_dev", "--manifest", "a.json", "--manifest", "b.json", "--plugin-assembly", "A=a.dll", "--webresources", "dist");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(
            "added   a.xml\nchanged b.xml\nremoved c.xml\nplugin  delete step Stray (12345678-0000-0000-0000-000000000000)\nweb     acme_/a.js\nacme_dev: Dev differs from the repository\n",
            Normalize(harness.Out.ToString()));
        Assert.AreEqual("solutions/acme_dev", seen!.SolutionFolder);
        CollectionAssert.AreEqual(new[] { "a.json", "b.json" }, seen.Manifests.ToArray());
        Assert.AreEqual("A", seen.Artifacts.PluginAssemblies.Single().Name);
        Assert.AreEqual("dist", seen.Artifacts.WebResourcesFolder);
        await ConnectedWith(write: false);
    }

    [TestMethod]
    public async Task EnvDiff_NoDifferences_ExitCode0_AndJson()
    {
        using var harness = await HarnessAsync();
        _alm.DiffAsync(_service, Arg.Any<EnvDiffRequest>(), Arg.Any<CancellationToken>()).Returns(new EnvDiffResult("acme_dev", new FolderDiff([], [], []), [], []));

        var text = await harness.RunAsync(Configure, "env", "diff", "--solution-folder", "s");
        var output = Normalize(harness.Out.ToString());
        harness.Out.GetStringBuilder().Clear();
        _alm.DiffAsync(_service, Arg.Any<EnvDiffRequest>(), Arg.Any<CancellationToken>()).Returns(Differences());
        var json = await harness.RunAsync(Configure, "env", "diff", "--solution-folder", "s", "--json");

        Assert.AreEqual(0, text);
        Assert.AreEqual("acme_dev: no differences\n", output);
        Assert.AreEqual(1, json);
        Assert.AreEqual(
            "{\"solution\":\"acme_dev\",\"different\":true,\"added\":[\"a.xml\"],\"changed\":[\"b.xml\"],\"removed\":[\"c.xml\"],"
            + "\"plugins\":[{\"action\":\"delete\",\"kind\":\"step\",\"id\":\"12345678-0000-0000-0000-000000000000\",\"name\":\"Stray\",\"fields\":[]}],\"webResources\":[\"acme_/a.js\"]}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task EnvDiff_AgainstTest_NeedsTheAllowFlag()
    {
        using var harness = await HarnessAsync("test");
        _alm.DiffAsync(_service, Arg.Any<EnvDiffRequest>(), Arg.Any<CancellationToken>()).Returns(new EnvDiffResult("acme_dev", new FolderDiff([], [], []), [], []));

        Assert.AreEqual(4, await harness.RunAsync(Configure, "env", "diff", "--solution-folder", "s"));
        Assert.AreEqual(0, await harness.RunAsync(Configure, "env", "diff", "--solution-folder", "s", "--allow-non-dev"));
    }

    [TestMethod]
    public async Task LockStatus_Text()
    {
        using var harness = await HarnessAsync();
        _alm.LockStatusAsync(_service, "dvt_DeploymentLock", Arg.Any<CancellationToken>()).Returns(
            new LockStatus(null, false),
            new LockStatus(new LockState("agent-a", _at, _at.AddMinutes(15)), false),
            new LockStatus(new LockState("agent-a", _at, _at.AddMinutes(15)), true));

        await harness.RunAsync(Configure, "lock", "status");
        await harness.RunAsync(Configure, "lock", "status");
        await harness.RunAsync(Configure, "lock", "status");

        Assert.AreEqual(
            "free\nheld by agent-a until 2026-12-10T08:15:00.0000000+00:00\nheld by agent-a until 2026-12-10T08:15:00.0000000+00:00 (expired)\n",
            Normalize(harness.Out.ToString()));
        await _connections.Received(3).ConnectAsync(Arg.Any<ConnectionProfile>(), Arg.Is<ConnectionRequest>(request => request.Write), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task LockStatus_Json_UsesTheNamedVariable()
    {
        using var harness = await HarnessAsync();
        _alm.LockStatusAsync(_service, "acme_Lock", Arg.Any<CancellationToken>()).Returns(new LockStatus(new LockState("agent-a", _at, _at.AddMinutes(15)), true));

        await harness.RunAsync(Configure, "lock", "status", "--lock-variable", "acme_Lock", "--json");

        Assert.AreEqual("{\"owner\":\"agent-a\",\"acquiredOn\":\"2026-12-10T08:00:00+00:00\",\"expiresOn\":\"2026-12-10T08:15:00+00:00\",\"expired\":true}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task LockRelease_PassesTheConfirmation_AndReportsTheReleasedLock()
    {
        using var harness = await HarnessAsync();
        _alm.ReleaseLockAsync(_service, "dvt_DeploymentLock", "agent-b", Arg.Any<CancellationToken>()).Returns(new LockState("agent-b", _at, _at));

        var quiet = await harness.RunAsync(Configure, "lock", "release", "--confirm", "agent-b");
        var text = harness.Out.ToString();
        await harness.RunAsync(Configure, "lock", "release", "--confirm", "agent-b", "--json");

        Assert.AreEqual(0, quiet);
        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual("{\"owner\":\"agent-b\",\"acquiredOn\":\"2026-12-10T08:00:00+00:00\",\"expiresOn\":\"2026-12-10T08:00:00+00:00\",\"expired\":false}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task LockRelease_WhenFree_JsonHasOnlyExpired()
    {
        using var harness = await HarnessAsync();
        _alm.ReleaseLockAsync(_service, "dvt_DeploymentLock", "x", Arg.Any<CancellationToken>()).Returns((LockState?)null);

        await harness.RunAsync(Configure, "lock", "release", "--confirm", "x", "--json");

        Assert.AreEqual("{\"expired\":false}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Profile_OptionSelectsTheProfile()
    {
        using var harness = await HarnessAsync();
        await harness.RunAsync("auth", "profile", "add", "other", "--url", "https://other.crm4.dynamics.com/", "--kind", "deviceCode", "--client-id", "c");
        _alm.LockStatusAsync(_service, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new LockStatus(null, false));

        await harness.RunAsync(Configure, "lock", "status", "--profile", "other");

        await _connections.Received(1).ConnectAsync(Arg.Is<ConnectionProfile>(profile => profile.Name == "other"), Arg.Any<ConnectionRequest>(), Arg.Any<CancellationToken>());
    }
}
