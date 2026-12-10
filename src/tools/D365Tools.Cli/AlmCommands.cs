// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Alm;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Diff;
using D365Tools.Alm.Export;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Push;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;

namespace D365Tools.Cli;

/// <summary>
/// The ALM commands against the shared Dev environment: <c>solution export</c>, <c>solution deploy</c>,
/// <c>push web</c>, <c>push plugin</c>, <c>env diff</c> and <c>lock</c>.
/// </summary>
internal sealed class AlmCommands
{
    /// <summary>The environment variable with the default lock owner.</summary>
    public const string LockOwnerVariable = "DVT_LOCK_OWNER";

    /// <summary>The owner of a run that does not take the lock.</summary>
    public const string DryRunOwner = "(dry run)";

    private readonly IAlmService _alm;
    private readonly IConnectionProfileStore _store;
    private readonly IDataverseConnectionFactory _connections;
    private readonly IEnvironmentVariables _environment;
    private readonly CommandRunner _runner;

    private readonly Argument<string> _solutionName = new("solution") { Description = "The unique name of the developer solution." };
    private readonly Argument<string> _deploySource = new("source") { Description = "The unpacked developer solution; in pipeline mode the managed solution zip." };
    private readonly PipelineDeployOptions _pipeline = new();
    private readonly Option<string> _profile = new("--profile") { Description = "The connection profile.", DefaultValueFactory = _ => "dev" };
    private readonly Option<string> _out = new("--out") { Description = "The unpacked solution folder in the repository.", Required = true };
    private readonly Option<string[]> _plugins = new("--plugin-assembly") { Description = "A built plug-in assembly as name=path; repeatable." };
    private readonly Option<string?> _webResources = new("--webresources") { Description = "The web resource build output folder with registration-summary.json." };
    private readonly Option<string[]> _sources = new("--source") { Description = "A source folder the build outputs must be newer than; repeatable." };
    private readonly Option<bool> _allowNonDev = new("--allow-non-dev") { Description = "Allow this read-only command against a non-Dev environment." };
    private readonly Option<string?> _lockOwner = new("--lock-owner") { Description = "The owner name for the deployment lock (default: " + LockOwnerVariable + ")." };
    private readonly Option<int> _lockMinutes = new("--lock-minutes") { Description = "How long the deployment lock lives at most.", DefaultValueFactory = _ => 15 };
    private readonly Option<string> _lockVariable = new("--lock-variable") { Description = "The environment variable that stores the deployment lock.", DefaultValueFactory = _ => "dvt_DeploymentLock" };
    private readonly Option<string> _webFolder = new("--webresources") { Description = "The web resource build output folder with registration-summary.json.", Required = true };
    private readonly Option<bool> _dryRun = new("--dry-run") { Description = "Only compare; upload nothing." };
    private readonly Option<string> _manifest = new("--manifest") { Description = "The registration manifest (registration.json).", Required = true };
    private readonly Option<string> _assembly = new("--assembly") { Description = "The built plug-in assembly.", Required = true };
    private readonly Option<bool> _apply = new("--apply") { Description = "Execute the plan; without it the plan is only shown." };
    private readonly Option<string[]> _manifests = new("--manifest") { Description = "A registration manifest to compare; repeatable." };
    private readonly Option<string> _diffFolder = new("--solution-folder") { Description = "The unpacked developer solution.", Required = true };
    private readonly Option<string> _confirm = new("--confirm") { Description = "The current owner of the lock, as confirmation.", Required = true };

    /// <summary>Creates the commands.</summary>
    /// <param name="alm">Runs the operations.</param>
    /// <param name="store">The profile store.</param>
    /// <param name="connections">Opens Dataverse sessions.</param>
    /// <param name="environment">The process environment.</param>
    /// <param name="runner">Binds the handlers.</param>
    public AlmCommands(IAlmService alm, IConnectionProfileStore store, IDataverseConnectionFactory connections, IEnvironmentVariables environment, CommandRunner runner)
    {
        _alm = alm;
        _store = store;
        _connections = connections;
        _environment = environment;
        _runner = runner;
    }

    /// <summary>Creates the <c>solution export</c> and <c>solution deploy</c> commands.</summary>
    /// <returns>The commands.</returns>
    public Command[] SolutionCommands() =>
    [
        Build("export", "Check the build, export a developer solution from Dev, unpack, normalize and update the repository folder.", ExportAsync, [_solutionName], [_out, _profile, _plugins, _webResources, _sources, _allowNonDev]),
        Build(
            "deploy",
            "Pack a developer solution with the build outputs and import it into Dev, holding the deployment lock; with --environment-url, import a managed zip from a pipeline.",
            DeployAsync,
            [_deploySource],
            [_profile, _plugins, _webResources, _lockOwner, _lockMinutes, _lockVariable, .. _pipeline.Options]),
    ];

    /// <summary>Creates the <c>push</c>, <c>env</c> and <c>lock</c> commands.</summary>
    /// <returns>The commands.</returns>
    public Command[] RootCommands() =>
    [
        new Command("push", "Upload build outputs to Dev.")
        {
            Build("web", "Upload and publish the changed web resources of a build.", PushWebAsync, [], [_webFolder, _profile, _dryRun, _lockOwner, _lockMinutes, _lockVariable]),
            Build("plugin", "Update a plug-in assembly and sync its steps from the manifest (dry run unless --apply).", PushPluginAsync, [], [_manifest, _assembly, _profile, _apply, _lockOwner, _lockMinutes, _lockVariable]),
        },
        new Command("env", "Compare the repository with an environment.")
        {
            Build("diff", "Compare solution source, registration and web resources with Dev; exit code 1 on a difference.", DiffAsync, [], [_diffFolder, _profile, _plugins, _webResources, _manifests, _allowNonDev]),
        },
        new Command("lock", "The Dev deployment lock.")
        {
            Build("status", "Show who holds the deployment lock.", LockStatusAsync, [], [_profile, _lockVariable]),
            Build("release", "Release the deployment lock of any owner; --confirm must name the current owner.", ReleaseLockAsync, [], [_confirm, _profile, _lockVariable]),
        },
    ];

    private Command Build(string name, string description, Func<CommandContext, Task<int>> handler, Argument[] arguments, Option[] options)
    {
        var command = new Command(name, description);
        Array.ForEach(arguments, command.Arguments.Add);
        Array.ForEach(options, command.Options.Add);
        _runner.Bind(command, handler);
        return command;
    }

    private async Task<int> ExportAsync(CommandContext context)
    {
        var request = new ExportRequest(context.Result.GetRequiredValue(_solutionName), context.Result.GetRequiredValue(_out), Artifacts(context), context.Result.GetValue(_sources)!);
        using var connection = await ConnectAsync(context, AlmOperation.Export);
        var result = await _alm.ExportAsync(connection.Service, request, context.CancellationToken);
        var document = ExportDocument.From(result);
        context.Output.Result(document, document.Write);
        return ExitCodes.Success;
    }

    private async Task<int> DeployAsync(CommandContext context)
    {
        if (_pipeline.IsRequested(context.Result))
        {
            return await DeployManagedAsync(context);
        }

        var request = new DeployRequest(context.Result.GetRequiredValue(_deploySource), Artifacts(context), Lock(context, needed: true));
        using var connection = await ConnectAsync(context, AlmOperation.Deploy);
        var result = await _alm.DeployAsync(connection.Service, request, context.CancellationToken);
        context.Output.Result(result);
        return ExitCodes.Success;
    }

    private async Task<int> DeployManagedAsync(CommandContext context)
    {
        Option[] devOnly = [_profile, _plugins, _webResources, _lockOwner, _lockMinutes, _lockVariable];
        if (devOnly.Any(option => context.Result.GetResult(option) is { Implicit: false }))
        {
            throw PipelineDeployOptions.Usage("--profile, build output and lock options do not apply to a pipeline deployment");
        }

        var request = new ManagedDeployRequest(context.Result.GetRequiredValue(_deploySource), _pipeline.StageAndUpgrade(context.Result));
        _alm.RequireManagedZip(request.Zip);
        using var connection = await _connections.ConnectAsync(_pipeline.Profile(context.Result), new ConnectionRequest(Write: true, AllowProductionWrite: true), context.CancellationToken);
        var result = await _alm.DeployManagedAsync(connection.Service, request, context.CancellationToken);
        context.Output.Result(result);
        return ExitCodes.Success;
    }

    private async Task<int> PushWebAsync(CommandContext context)
    {
        var dryRun = context.Result.GetValue(_dryRun);
        var request = new WebPushRequest(context.Result.GetRequiredValue(_webFolder), Lock(context, needed: !dryRun), dryRun);
        using var connection = await ConnectAsync(context, AlmOperation.Push);
        var result = await _alm.PushWebAsync(connection.Service, request, context.CancellationToken);
        context.Output.Result(
            new WebPushDocument(result.Changed, result.WebResources.Count, result.Applied),
            dryRun ? writer => result.Changed.ToList().ForEach(name => writer.WriteLine("would upload " + name)) : null);
        return ExitCodes.Success;
    }

    private async Task<int> PushPluginAsync(CommandContext context)
    {
        var apply = context.Result.GetValue(_apply);
        var request = new PluginPushRequest(context.Result.GetRequiredValue(_manifest), context.Result.GetRequiredValue(_assembly), Lock(context, needed: apply), apply);
        using var connection = await ConnectAsync(context, AlmOperation.Push);
        var result = await _alm.PushPluginAsync(connection.Service, request, context.CancellationToken);
        context.Output.Result(
            new PluginPushDocument(result.Assembly, result.Plan.Select(PlanView.From).ToList(), result.Applied),
            apply ? null : writer => AlmText.WritePlan(writer, result.Plan));
        return ExitCodes.Success;
    }

    private async Task<int> DiffAsync(CommandContext context)
    {
        var request = new EnvDiffRequest(context.Result.GetRequiredValue(_diffFolder), Artifacts(context), context.Result.GetValue(_manifests)!);
        using var connection = await ConnectAsync(context, AlmOperation.Diff);
        var result = await _alm.DiffAsync(connection.Service, request, context.CancellationToken);
        var document = EnvDiffDocument.From(result);
        context.Output.Result(document, document.Write);
        return result.HasDifferences ? ExitCodes.Failure : ExitCodes.Success;
    }

    private async Task<int> LockStatusAsync(CommandContext context)
    {
        using var connection = await ConnectAsync(context, AlmOperation.Lock);
        var status = await _alm.LockStatusAsync(connection.Service, context.Result.GetRequiredValue(_lockVariable), context.CancellationToken);
        var document = LockDocument.From(status.Holder, status.Expired);
        context.Output.Result(document, document.Write);
        return ExitCodes.Success;
    }

    private async Task<int> ReleaseLockAsync(CommandContext context)
    {
        using var connection = await ConnectAsync(context, AlmOperation.Lock);
        var released = await _alm.ReleaseLockAsync(connection.Service, context.Result.GetRequiredValue(_lockVariable), context.Result.GetRequiredValue(_confirm), context.CancellationToken);
        context.Output.Result(LockDocument.From(released, expired: false));
        return ExitCodes.Success;
    }

    private async Task<DataverseConnection> ConnectAsync(CommandContext context, AlmOperation operation)
    {
        var profile = await _store.GetAsync(context.Result.GetRequiredValue(_profile), context.CancellationToken);
        EnvironmentGuard.Require(profile, operation, context.Result.GetValue(_allowNonDev));
        return await _connections.ConnectAsync(profile, new ConnectionRequest(Write: !EnvironmentGuard.IsReadOnly(operation)), context.CancellationToken);
    }

    private BuildArtifacts Artifacts(CommandContext context) =>
        new(context.Result.GetValue(_plugins)!.Select(PluginAssemblyInput.Parse).ToList(), context.Result.GetValue(_webResources));

    private LockRequest Lock(CommandContext context, bool needed)
    {
        var owner = context.Result.GetValue(_lockOwner) ?? _environment.Read(LockOwnerVariable) ?? (needed ? null : DryRunOwner);
        if (string.IsNullOrWhiteSpace(owner))
        {
            throw new D365Exception(CliKeys.UsageInvalid, new TranslationArgument("reason", "give --lock-owner or set " + LockOwnerVariable));
        }

        var minutes = context.Result.GetValue(_lockMinutes);
        if (minutes < 1)
        {
            throw new D365Exception(CliKeys.UsageInvalid, new TranslationArgument("reason", "--lock-minutes must be at least 1"));
        }

        return new LockRequest(owner, TimeSpan.FromMinutes(minutes), context.Result.GetRequiredValue(_lockVariable));
    }
}
