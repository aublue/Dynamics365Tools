// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm;
using D365Tools.Alm.Locking;
using D365Tools.ConfigData;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Cli;

/// <summary>
/// The configuration data commands <c>data export</c>, <c>data import</c>, <c>data diff</c> and <c>data convert</c>. With a profile they run
/// against Dev (reads elsewhere only with <c>--allow-non-dev</c>); Test and production are reached only in pipeline
/// mode, with the same options as the pipeline deployment of solutions.
/// </summary>
internal sealed class DataCommands
{
    private const string StageAndUpgrade = "--stage-and-upgrade";

    private readonly IConfigDataService _service;
    private readonly IConnectionProfileStore _store;
    private readonly IDataverseConnectionFactory _connections;
    private readonly IEnvironmentVariables _environment;
    private readonly ILockStoreFactory _locks;
    private readonly IAlmClock _clock;
    private readonly CommandRunner _runner;

    private readonly PipelineDeployOptions _pipeline = new();
    private readonly Option<string> _data = new("--data") { Description = "The folder with data_schema.xml and data.xml, or a Configuration Migration zip.", DefaultValueFactory = _ => "configdata" };
    private readonly Option<string?> _schema = new("--schema") { Description = "The schema file (default: data_schema.xml of the folder or zip)." };
    private readonly Option<string?> _deletions = new("--deletions") { Description = "The deletion list (default: deletions.json of the folder, when it exists)." };
    private readonly Option<string> _out = new("--out") { Description = "The folder or zip to write.", Required = true };
    private readonly Option<string> _profile = new("--profile") { Description = "The connection profile.", DefaultValueFactory = _ => "dev" };
    private readonly Option<bool> _allowNonDev = new("--allow-non-dev") { Description = "Allow this read-only command against a non-Dev environment." };
    private readonly Option<bool> _apply = new("--apply") { Description = "Execute the plan; without it the plan is only shown." };
    private readonly Option<int> _batchSize = new("--batch-size") { Description = "Requests per ExecuteMultiple batch (1 to 1000).", DefaultValueFactory = _ => 200 };
    private readonly Option<string?> _lockOwner = new("--lock-owner") { Description = "The owner name for the deployment lock (default: " + AlmCommands.LockOwnerVariable + ")." };
    private readonly Option<int> _lockMinutes = new("--lock-minutes") { Description = "How long the deployment lock lives at most.", DefaultValueFactory = _ => 15 };
    private readonly Option<string> _lockVariable = new("--lock-variable") { Description = "The environment variable that stores the deployment lock.", DefaultValueFactory = _ => "dvt_DeploymentLock" };

    /// <summary>Creates the commands.</summary>
    /// <param name="data">Runs the operations.</param>
    /// <param name="store">The profile store.</param>
    /// <param name="connections">Opens Dataverse sessions.</param>
    /// <param name="environment">The process environment.</param>
    /// <param name="locks">Creates the deployment lock store of an environment.</param>
    /// <param name="clock">The clock of the deployment lock.</param>
    /// <param name="runner">Binds the handlers.</param>
    public DataCommands(
        IConfigDataService data,
        IConnectionProfileStore store,
        IDataverseConnectionFactory connections,
        IEnvironmentVariables environment,
        ILockStoreFactory locks,
        IAlmClock clock,
        CommandRunner runner)
    {
        _service = data;
        _store = store;
        _connections = connections;
        _environment = environment;
        _locks = locks;
        _clock = clock;
        _runner = runner;
    }

    private Option[] PipelineOptions => _pipeline.Options.Where(option => option.Name != StageAndUpgrade).ToArray();

    /// <summary>Creates the <c>data</c> command.</summary>
    /// <returns>The command.</returns>
    public Command Create() => new("data", "Configuration and reference data in the Configuration Migration format.")
    {
        Build("export", "Export the records the schema selects from Dev into data.xml.", ExportAsync, [_data, _schema, _deletions, _profile, _allowNonDev]),
        Build(
            "import",
            "Import data.xml and the deletion list into Dev (dry run unless --apply); with --environment-url, import from a pipeline.",
            ImportAsync,
            [_data, _schema, _deletions, _profile, _apply, _batchSize, _lockOwner, _lockMinutes, _lockVariable, .. PipelineOptions]),
        Build("diff", "Compare the data with the environment; exit code 1 on a difference.", DiffAsync, [_data, _schema, _deletions, _profile, _allowNonDev, .. PipelineOptions]),
        Build("convert", "Write the data of a folder or zip, normalized, into another folder or zip.", ConvertAsync, [_data, _schema, _out]),
    };

    private Command Build(string name, string description, Func<CommandContext, Task<int>> handler, Option[] options)
    {
        var command = new Command(name, description);
        Array.ForEach(options, command.Options.Add);
        _runner.Bind(command, handler);
        return command;
    }

    private async Task<int> ExportAsync(CommandContext context)
    {
        using var connection = await ConnectAsync(context, DataOperation.Export);
        var result = await _service.ExportAsync(connection.Service, Source(context), context.CancellationToken);
        var document = DataExportDocument.From(result);
        context.Output.Result(document, document.Write);
        return ExitCodes.Success;
    }

    private async Task<int> ImportAsync(CommandContext context)
    {
        var pipeline = _pipeline.IsRequested(context.Result);
        var apply = context.Result.GetValue(_apply);
        var lockRequest = apply && !pipeline ? Lock(context) : null;
        using var connection = pipeline ? await PipelineAsync(context, write: true, _lockOwner, _lockMinutes, _lockVariable) : await ConnectAsync(context, DataOperation.Import);
        var request = new ImportRequest(
            Source(context),
            apply,
            context.Result.GetValue(_batchSize),
            lockRequest is null ? null : Acquire(lockRequest, connection.Service));
        var result = await _service.ImportAsync(connection.Service, request, context.CancellationToken);
        var document = DataImportDocument.From(result);
        context.Output.Result(document, document.Write);
        return ExitCodes.Success;
    }

    private async Task<int> DiffAsync(CommandContext context)
    {
        using var connection = _pipeline.IsRequested(context.Result) ? await PipelineAsync(context, write: false) : await ConnectAsync(context, DataOperation.Diff);
        var result = await _service.DiffAsync(connection.Service, Source(context), context.CancellationToken);
        var document = DataDiffDocument.From(result);
        context.Output.Result(document, document.Write);
        return result.HasDifferences ? ExitCodes.Failure : ExitCodes.Success;
    }

    private Task<int> ConvertAsync(CommandContext context)
    {
        var result = _service.Convert(new DataSource(context.Result.GetRequiredValue(_data), context.Result.GetValue(_schema)), context.Result.GetRequiredValue(_out));
        var document = DataExportDocument.From(result);
        context.Output.Result(document, document.Write);
        return Task.FromResult(ExitCodes.Success);
    }

    private DataSource Source(CommandContext context) =>
        new(context.Result.GetRequiredValue(_data), context.Result.GetValue(_schema), context.Result.GetValue(_deletions));

    private async Task<DataverseConnection> ConnectAsync(CommandContext context, DataOperation operation)
    {
        var profile = await _store.GetAsync(context.Result.GetRequiredValue(_profile), context.CancellationToken);
        DataGuard.Require(profile, operation, context.Result.GetValue(_allowNonDev));
        return await _connections.ConnectAsync(profile, new ConnectionRequest(Write: !DataGuard.IsReadOnly(operation)), context.CancellationToken);
    }

    private Task<DataverseConnection> PipelineAsync(CommandContext context, bool write, params Option[] refused)
    {
        Option[] profileOnly = [_profile, _allowNonDev, .. refused];
        if (profileOnly.Any(option => context.Result.GetResult(option) is { Implicit: false }))
        {
            throw PipelineDeployOptions.Usage("--profile, --allow-non-dev and lock options do not apply in pipeline mode");
        }

        return _connections.ConnectAsync(_pipeline.Profile(context.Result), new ConnectionRequest(Write: write, AllowProductionWrite: write), context.CancellationToken);
    }

    private LockRequest Lock(CommandContext context)
    {
        var owner = context.Result.GetValue(_lockOwner) ?? _environment.Read(AlmCommands.LockOwnerVariable);
        var minutes = context.Result.GetValue(_lockMinutes);
        if (string.IsNullOrWhiteSpace(owner) || minutes < 1)
        {
            throw new D365Exception(CliKeys.UsageInvalid, new TranslationArgument("reason", "give --lock-owner (or set " + AlmCommands.LockOwnerVariable + ") and --lock-minutes of at least 1"));
        }

        return new LockRequest(owner, TimeSpan.FromMinutes(minutes), context.Result.GetRequiredValue(_lockVariable));
    }

    private Func<CancellationToken, Task<IAsyncDisposable>> Acquire(LockRequest request, IOrganizationServiceAsync2 service) =>
        async cancellationToken => await new DeploymentLock(_locks.Create(service, request.VariableName), _clock).AcquireAsync(request.Owner, request.Duration, cancellationToken);
}
