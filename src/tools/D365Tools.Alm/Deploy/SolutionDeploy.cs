// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Dataverse;
using D365Tools.Alm.Export;
using D365Tools.Alm.Packaging;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Alm.Deploy;

/// <summary>What <c>solution deploy</c> does.</summary>
/// <param name="SolutionFolder">The unpacked developer solution in the repository.</param>
/// <param name="Artifacts">The build outputs that replace the mapped files.</param>
/// <param name="Lock">The deployment lock to hold during the import.</param>
public sealed record DeployRequest(string SolutionFolder, BuildArtifacts Artifacts, Locking.LockRequest Lock);

/// <summary>What a pipeline deployment does: import a managed zip built by the pipeline.</summary>
/// <param name="Zip">The managed solution zip.</param>
/// <param name="StageAndUpgrade">Import with stage and upgrade instead of a plain (update) import.</param>
public sealed record ManagedDeployRequest(string Zip, bool StageAndUpgrade);

/// <summary>The outcome of a deployment.</summary>
/// <param name="SolutionName">The solution.</param>
/// <param name="AsyncOperationId">The import's system job.</param>
/// <param name="MappedFiles">The number of files replaced with build outputs.</param>
public sealed record DeployResult(string SolutionName, Guid AsyncOperationId, int MappedFiles);

/// <summary>How the import is watched.</summary>
/// <param name="PollInterval">The wait between two status reads.</param>
/// <param name="Timeout">The longest wait for the import.</param>
public sealed record ImportPolling(TimeSpan PollInterval, TimeSpan Timeout)
{
    /// <summary>Gets the defaults: every 5 seconds, at most 30 minutes.</summary>
    public static ImportPolling Default { get; } = new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(30));
}

/// <summary>Packs the unmanaged developer solution with the build outputs and imports it asynchronously into Dev.</summary>
internal sealed class SolutionDeploy
{
    private const int Succeeded = 30;
    private const int Failed = 31;
    private const int Canceled = 32;

    private readonly ISolutionPackager _packager;
    private readonly IAlmClock _clock;
    private readonly ImportPolling _polling;

    public SolutionDeploy(ISolutionPackager packager, IAlmClock clock, ImportPolling polling)
    {
        _packager = packager;
        _clock = clock;
        _polling = polling;
    }

    /// <summary>Packs the solution into the temporary folder.</summary>
    /// <param name="request">The request.</param>
    /// <param name="work">The temporary folder.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The zip file and the number of mapped files.</returns>
    public async Task<(string Zip, int Mapped)> PackAsync(DeployRequest request, TemporaryFolder work, CancellationToken cancellationToken)
    {
        var binaries = MappedBinaries.Find(request.SolutionFolder, request.Artifacts);
        var missing = binaries.FirstOrDefault(binary => !File.Exists(binary.Built));
        if (missing is not null)
        {
            throw new D365Exception(AlmErrorKeys.BuildOutputMissing, new TranslationArgument("path", missing.Built));
        }

        string? map = null;
        if (binaries.Count > 0)
        {
            map = work.Combine("mapping.xml");
            await File.WriteAllTextAsync(map, PackMapping.Render(MappedBinaries.ToMapping(request.SolutionFolder, binaries)), new UTF8Encoding(false), cancellationToken);
        }

        var zip = work.Combine("solution.zip");
        await _packager.PackUnmanagedAsync(request.SolutionFolder, zip, map, cancellationToken);
        return (zip, binaries.Count);
    }

    /// <summary>Imports the zip and waits for the system job.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="zip">The solution zip.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the system job.</returns>
    public async Task<Guid> ImportAsync(IOrganizationServiceAsync2 service, string zip, CancellationToken cancellationToken)
    {
        var request = new ImportSolutionAsyncRequest
        {
            CustomizationFile = await File.ReadAllBytesAsync(zip, cancellationToken),
            OverwriteUnmanagedCustomizations = false,
            PublishWorkflows = true,
        };
        var response = (ImportSolutionAsyncResponse)await service.ExecuteAsync(request, cancellationToken);
        await WaitAsync(service, response.AsyncOperationId, cancellationToken);
        return response.AsyncOperationId;
    }

    /// <summary>Imports a managed zip, with stage and upgrade when asked, and waits for the system job.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the system job.</returns>
    public async Task<Guid> ImportManagedAsync(IOrganizationServiceAsync2 service, ManagedDeployRequest request, CancellationToken cancellationToken)
    {
        var content = await File.ReadAllBytesAsync(request.Zip, cancellationToken);
        var job = request.StageAndUpgrade
            ? ((StageAndUpgradeAsyncResponse)await service.ExecuteAsync(new StageAndUpgradeAsyncRequest { CustomizationFile = content, OverwriteUnmanagedCustomizations = false, PublishWorkflows = true }, cancellationToken)).AsyncOperationId
            : ((ImportSolutionAsyncResponse)await service.ExecuteAsync(new ImportSolutionAsyncRequest { CustomizationFile = content, OverwriteUnmanagedCustomizations = false, PublishWorkflows = true }, cancellationToken)).AsyncOperationId;
        await WaitAsync(service, job, cancellationToken);
        return job;
    }

    private async Task WaitAsync(IOrganizationServiceAsync2 service, Guid jobId, CancellationToken cancellationToken)
    {
        var deadline = _clock.Now + _polling.Timeout;
        while (_clock.Now < deadline)
        {
            var job = await service.RetrieveAsync(
                SystemTables.AsyncOperation.Table,
                jobId,
                new ColumnSet(SystemTables.AsyncOperation.StatusCode, SystemTables.AsyncOperation.Message, SystemTables.AsyncOperation.FriendlyMessage),
                cancellationToken);
            if (IsFinished(job))
            {
                return;
            }

            await _clock.DelayAsync(_polling.PollInterval, cancellationToken);
        }

        throw new D365Exception(AlmErrorKeys.ImportTimeout, new TranslationArgument("minutes", _polling.Timeout.TotalMinutes.ToString(CultureInfo.InvariantCulture)));
    }

    private static bool IsFinished(Entity job)
    {
        var status = job.GetAttributeValue<OptionSetValue>(SystemTables.AsyncOperation.StatusCode)?.Value;
        if (status is Failed or Canceled)
        {
            var message = job.GetAttributeValue<string>(SystemTables.AsyncOperation.FriendlyMessage)
                ?? job.GetAttributeValue<string>(SystemTables.AsyncOperation.Message)
                ?? string.Empty;
            throw new D365Exception(
                AlmErrorKeys.ImportFailed,
                new TranslationArgument("status", status == Failed ? "failed" : "canceled"),
                new TranslationArgument("message", message));
        }

        return status == Succeeded;
    }
}
