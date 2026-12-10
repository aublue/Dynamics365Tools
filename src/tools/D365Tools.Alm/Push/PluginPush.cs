// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.Alm.Push;

/// <summary>What <c>push plugin</c> does.</summary>
/// <param name="ManifestPath">The registration manifest (<c>registration.json</c>).</param>
/// <param name="AssemblyPath">The built plug-in assembly.</param>
/// <param name="Lock">The deployment lock to hold while applying.</param>
/// <param name="Apply">Execute the plan; without it the plan is only reported (dry run).</param>
public sealed record PluginPushRequest(string ManifestPath, string AssemblyPath, Locking.LockRequest Lock, bool Apply);

/// <summary>The outcome of a plug-in push.</summary>
/// <param name="Assembly">The assembly name.</param>
/// <param name="Plan">The changes, in execution order.</param>
/// <param name="Applied">Whether the plan was executed.</param>
public sealed record PluginPushResult(string Assembly, IReadOnlyList<PlanItem> Plan, bool Applied);

/// <summary>Plans the registration of a manifest against the environment.</summary>
internal static class PluginPush
{
    /// <summary>Reads a manifest file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The manifest.</returns>
    public static PluginManifest ReadManifest(string path) =>
        File.Exists(path)
            ? ManifestJson.Deserialize(File.ReadAllText(path))
            : throw new D365Exception(Solutions.SolutionErrorKeys.FileNotFound, new TranslationArgument("path", path));

    /// <summary>Reads the built assembly and checks that it is the one the manifest describes.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="path">The assembly file.</param>
    /// <returns>The content.</returns>
    public static byte[] ReadAssembly(PluginManifest manifest, string path)
    {
        if (!File.Exists(path))
        {
            throw new D365Exception(RegistrationErrorKeys.AssemblyNotFound, new TranslationArgument("path", path));
        }

        var name = AssemblyName.GetAssemblyName(path).Name;
        return name == manifest.Assembly.Name
            ? File.ReadAllBytes(path)
            : throw new D365Exception(AlmErrorKeys.AssemblyMismatch, new TranslationArgument("expected", manifest.Assembly.Name), new TranslationArgument("actual", name));
    }

    /// <summary>Plans the changes.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="desired">The desired registration.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The plan.</returns>
    public static async Task<IReadOnlyList<PlanItem>> PlanAsync(IOrganizationServiceAsync2 service, RegistrationState desired, CancellationToken cancellationToken)
    {
        var actual = await RegistrationReader.ReadAsync(service, desired.Assembly!, desired.Assembly!.ContentHash is not null, cancellationToken);
        return RegistrationPlanner.Plan(desired, actual);
    }
}
