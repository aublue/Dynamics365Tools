// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Deploy;
using D365Tools.Alm.Diff;
using D365Tools.Alm.Export;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Packaging;
using D365Tools.Alm.Push;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Alm;

/// <summary>The ALM operations on a Dev session. The caller has checked the environment with <see cref="EnvironmentGuard"/>.</summary>
public interface IAlmService
{
    /// <summary>Checks the build, exports the solution and updates the repository folder.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<ExportResult> ExportAsync(IOrganizationServiceAsync2 service, ExportRequest request, CancellationToken cancellationToken);

    /// <summary>Packs the solution with the build outputs and imports it while holding the deployment lock.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<DeployResult> DeployAsync(IOrganizationServiceAsync2 service, DeployRequest request, CancellationToken cancellationToken);

    /// <summary>Checks, without any connection, that a solution zip is a managed solution.</summary>
    /// <param name="zip">The solution zip.</param>
    /// <returns>The unique name of the solution.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The zip is missing, unreadable or unmanaged (<see cref="AlmErrorKeys.NotManaged"/>).</exception>
    string RequireManagedZip(string zip);

    /// <summary>Imports a managed solution zip built by the pipeline, optionally as stage and upgrade; takes no lock.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<DeployResult> DeployManagedAsync(IOrganizationServiceAsync2 service, ManagedDeployRequest request, CancellationToken cancellationToken);

    /// <summary>Uploads and publishes the changed web resources while holding the deployment lock.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<WebPushResult> PushWebAsync(IOrganizationServiceAsync2 service, WebPushRequest request, CancellationToken cancellationToken);

    /// <summary>Plans, and with <see cref="PluginPushRequest.Apply"/> executes, the registration of a manifest.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<PluginPushResult> PushPluginAsync(IOrganizationServiceAsync2 service, PluginPushRequest request, CancellationToken cancellationToken);

    /// <summary>Compares the repository with the environment; writes nothing.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<EnvDiffResult> DiffAsync(IOrganizationServiceAsync2 service, EnvDiffRequest request, CancellationToken cancellationToken);

    /// <summary>Reads the deployment lock.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="variableName">The schema name of the lock variable.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The status.</returns>
    Task<LockStatus> LockStatusAsync(IOrganizationServiceAsync2 service, string variableName, CancellationToken cancellationToken);

    /// <summary>Releases the deployment lock of any owner after confirmation.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="variableName">The schema name of the lock variable.</param>
    /// <param name="confirmOwner">The owner the caller expects to hold the lock.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The released lock; <see langword="null"/> when nobody held it.</returns>
    Task<LockState?> ReleaseLockAsync(IOrganizationServiceAsync2 service, string variableName, string confirmOwner, CancellationToken cancellationToken);
}

/// <summary>Default <see cref="IAlmService"/>.</summary>
public sealed class AlmService : IAlmService
{
    private readonly ILockStoreFactory _locks;
    private readonly IAlmClock _clock;
    private readonly SolutionExport _export;
    private readonly SolutionDeploy _deploy;

    /// <summary>Creates the service.</summary>
    /// <param name="packager">Packs and unpacks solutions.</param>
    /// <param name="locks">Creates the lock store of a session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="polling">How imports are watched.</param>
    public AlmService(ISolutionPackager packager, ILockStoreFactory locks, IAlmClock clock, ImportPolling polling)
    {
        _locks = locks;
        _clock = clock;
        _export = new SolutionExport(packager);
        _deploy = new SolutionDeploy(packager, clock, polling);
    }

    /// <inheritdoc/>
    public async Task<ExportResult> ExportAsync(IOrganizationServiceAsync2 service, ExportRequest request, CancellationToken cancellationToken)
    {
        BuildFreshness.Check(request.Artifacts, request.SourceFolders);
        using var work = new TemporaryFolder();
        var result = await _export.ExportAsync(service, request, work, cancellationToken);
        result.Diff.Apply(work.Combine("src"), request.OutputFolder);
        return result;
    }

    /// <inheritdoc/>
    public async Task<DeployResult> DeployAsync(IOrganizationServiceAsync2 service, DeployRequest request, CancellationToken cancellationToken)
    {
        var name = SolutionSource.ReadUniqueName(request.SolutionFolder);
        using var work = new TemporaryFolder();
        var (zip, mapped) = await _deploy.PackAsync(request, work, cancellationToken);
        await using var lease = await Lock(service, request.Lock, cancellationToken);
        var job = await _deploy.ImportAsync(service, zip, cancellationToken);
        return new DeployResult(name, job, mapped);
    }

    /// <inheritdoc/>
    public string RequireManagedZip(string zip) => ManagedZip.ReadUniqueName(zip);

    /// <inheritdoc/>
    public async Task<DeployResult> DeployManagedAsync(IOrganizationServiceAsync2 service, ManagedDeployRequest request, CancellationToken cancellationToken)
    {
        var name = ManagedZip.ReadUniqueName(request.Zip);
        var job = await _deploy.ImportManagedAsync(service, request, cancellationToken);
        return new DeployResult(name, job, 0);
    }

    /// <inheritdoc/>
    public async Task<WebPushResult> PushWebAsync(IOrganizationServiceAsync2 service, WebPushRequest request, CancellationToken cancellationToken)
    {
        var (states, ids) = await WebResourcePush.CompareAsync(service, request.WebResourcesFolder, cancellationToken);
        WebResourcePush.RequireExisting(states);
        var apply = !request.DryRun && states.Any(state => !state.IsCurrent);
        if (apply)
        {
            await using var lease = await Lock(service, request.Lock, cancellationToken);
            await WebResourcePush.ApplyAsync(service, request.WebResourcesFolder, states, ids, cancellationToken);
        }

        return new WebPushResult(states, apply);
    }

    /// <inheritdoc/>
    public async Task<PluginPushResult> PushPluginAsync(IOrganizationServiceAsync2 service, PluginPushRequest request, CancellationToken cancellationToken)
    {
        var manifest = PluginPush.ReadManifest(request.ManifestPath);
        var content = PluginPush.ReadAssembly(manifest, request.AssemblyPath);
        var desired = RegistrationState.FromManifest(manifest, content);
        var plan = await PluginPush.PlanAsync(service, desired, cancellationToken);
        var apply = request.Apply && plan.Count > 0;
        if (apply)
        {
            await using var lease = await Lock(service, request.Lock, cancellationToken);
            await RegistrationWriter.ApplyAsync(service, plan, desired, content, cancellationToken);
        }

        return new PluginPushResult(manifest.Assembly.Name, plan, apply);
    }

    /// <inheritdoc/>
    public async Task<EnvDiffResult> DiffAsync(IOrganizationServiceAsync2 service, EnvDiffRequest request, CancellationToken cancellationToken)
    {
        var name = SolutionSource.ReadUniqueName(request.SolutionFolder);
        using var work = new TemporaryFolder();
        var export = await _export.ExportAsync(service, new ExportRequest(name, request.SolutionFolder, request.Artifacts, []), work, cancellationToken);
        var plugins = new List<PlanItem>();
        foreach (var path in request.Manifests)
        {
            var manifest = PluginPush.ReadManifest(path);
            var assembly = EnvDiffResult.AssemblyPath(request.Artifacts, manifest.Assembly.Name);
            var content = assembly is null ? null : PluginPush.ReadAssembly(manifest, assembly);
            plugins.AddRange(await PluginPush.PlanAsync(service, RegistrationState.FromManifest(manifest, content), cancellationToken));
        }

        var web = request.Artifacts.WebResourcesFolder is { } folder
            ? (await WebResourcePush.CompareAsync(service, folder, cancellationToken)).States.Where(state => !state.IsCurrent).Select(state => state.Name).ToList()
            : [];
        return new EnvDiffResult(name, export.Diff, plugins, web);
    }

    /// <inheritdoc/>
    public Task<LockStatus> LockStatusAsync(IOrganizationServiceAsync2 service, string variableName, CancellationToken cancellationToken) =>
        new DeploymentLock(_locks.Create(service, variableName), _clock).StatusAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<LockState?> ReleaseLockAsync(IOrganizationServiceAsync2 service, string variableName, string confirmOwner, CancellationToken cancellationToken) =>
        new DeploymentLock(_locks.Create(service, variableName), _clock).ForceReleaseAsync(confirmOwner, cancellationToken);

    private Task<LockLease> Lock(IOrganizationServiceAsync2 service, LockRequest request, CancellationToken cancellationToken) =>
        new DeploymentLock(_locks.Create(service, request.VariableName), _clock).AcquireAsync(request.Owner, request.Duration, cancellationToken);
}
