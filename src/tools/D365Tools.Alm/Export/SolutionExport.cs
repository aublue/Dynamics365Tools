// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Packaging;
using D365Tools.Solutions;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Alm.Export;

/// <summary>What <c>solution export</c> does.</summary>
/// <param name="SolutionName">The unique name of the developer solution.</param>
/// <param name="OutputFolder">The unpacked solution folder in the repository.</param>
/// <param name="Artifacts">The build outputs the solution contains.</param>
/// <param name="SourceFolders">The source folders the build outputs must be newer than.</param>
public sealed record ExportRequest(string SolutionName, string OutputFolder, BuildArtifacts Artifacts, IReadOnlyList<string> SourceFolders);

/// <summary>The outcome of an export.</summary>
/// <param name="SolutionName">The solution.</param>
/// <param name="Diff">How the repository folder changed (or would change).</param>
/// <param name="NormalizedFiles">The number of files the normalization changed after unpacking.</param>
/// <param name="DetachedBinaries">The exported binaries that were removed because the build output replaces them.</param>
public sealed record ExportResult(string SolutionName, FolderDiff Diff, int NormalizedFiles, IReadOnlyList<string> DetachedBinaries);

/// <summary>
/// Exports a developer solution as unmanaged and managed zip, unpacks both into one source folder, normalizes it and
/// removes the binaries that the pack mapping replaces with build outputs.
/// </summary>
internal sealed class SolutionExport
{
    private readonly ISolutionPackager _packager;

    public SolutionExport(ISolutionPackager packager)
    {
        _packager = packager;
    }

    /// <summary>Exports into a temporary folder and compares it with the repository folder; writes nothing to the repository.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="work">The temporary folder that receives the unpacked solution in <c>src</c>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    public async Task<ExportResult> ExportAsync(IOrganizationServiceAsync2 service, ExportRequest request, TemporaryFolder work, CancellationToken cancellationToken)
    {
        var zip = work.Combine(request.SolutionName + ".zip");
        await File.WriteAllBytesAsync(zip, await ExportZipAsync(service, request.SolutionName, managed: false, cancellationToken), cancellationToken);
        await File.WriteAllBytesAsync(work.Combine(request.SolutionName + "_managed.zip"), await ExportZipAsync(service, request.SolutionName, managed: true, cancellationToken), cancellationToken);
        var source = work.Combine("src");
        await _packager.UnpackAsync(zip, source, cancellationToken);
        var normalized = SolutionNormalizer.Normalize(source, checkOnly: false);
        var detached = MappedBinaries.Detach(source, MappedBinaries.Find(source, request.Artifacts));
        return new ExportResult(request.SolutionName, FolderDiff.Compare(source, request.OutputFolder), normalized.Changed.Count, detached);
    }

    private static async Task<byte[]> ExportZipAsync(IOrganizationServiceAsync2 service, string name, bool managed, CancellationToken cancellationToken)
    {
        var response = (ExportSolutionResponse)await service.ExecuteAsync(new ExportSolutionRequest { SolutionName = name, Managed = managed }, cancellationToken);
        return response.ExportSolutionFile;
    }
}
