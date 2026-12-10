// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Alm.Dataverse;
using D365Tools.Alm.Export;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Table = D365Tools.Alm.Dataverse.SystemTables.WebResource;

namespace D365Tools.Alm.Push;

/// <summary>What <c>push web</c> does.</summary>
/// <param name="WebResourcesFolder">The web resource build output folder with <c>registration-summary.json</c>.</param>
/// <param name="Lock">The deployment lock to hold while uploading.</param>
/// <param name="DryRun">Only compare; upload nothing.</param>
public sealed record WebPushRequest(string WebResourcesFolder, Locking.LockRequest Lock, bool DryRun);

/// <summary>A built web resource compared with the environment.</summary>
/// <param name="Name">The web resource name.</param>
/// <param name="LocalHash">The SHA-256 of the built file, lower-case hex.</param>
/// <param name="RemoteHash">The SHA-256 of the content in the environment; <see langword="null"/> when it does not exist there.</param>
public sealed record WebResourceState(string Name, string LocalHash, string? RemoteHash)
{
    /// <summary>Gets a value indicating whether the environment has the same content.</summary>
    public bool IsCurrent => LocalHash == RemoteHash;
}

/// <summary>The outcome of a web resource push.</summary>
/// <param name="WebResources">Every web resource of the build, ordered by name.</param>
/// <param name="Applied">Whether the changed web resources were uploaded and published.</param>
public sealed record WebPushResult(IReadOnlyList<WebResourceState> WebResources, bool Applied)
{
    /// <summary>Gets the web resources whose content differs from the environment.</summary>
    public IReadOnlyList<string> Changed => WebResources.Where(resource => !resource.IsCurrent).Select(resource => resource.Name).ToList();
}

/// <summary>Compares built web resources with the environment by content hash and uploads and publishes only changed ones.</summary>
internal static class WebResourcePush
{
    /// <summary>Compares the build output with the environment in one query.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="folder">The build output folder.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The states and the ids of the web resources found in the environment.</returns>
    public static async Task<(IReadOnlyList<WebResourceState> States, IReadOnlyDictionary<string, Guid> Ids)> CompareAsync(
        IOrganizationServiceAsync2 service,
        string folder,
        CancellationToken cancellationToken)
    {
        var names = new BuildArtifacts([], folder).WebResourceNames().Order(StringComparer.Ordinal).ToList();
        var remote = names.Count == 0 ? [] : await RetrieveAsync(service, names, cancellationToken);
        var states = names
            .Select(name => new WebResourceState(name, Hash(File.ReadAllBytes(Path.Combine(folder, name))), remote.TryGetValue(name, out var row) ? RemoteHash(row) : null))
            .ToList();
        return (states, remote.ToDictionary(pair => pair.Key, pair => pair.Value.Id, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Uploads the changed web resources and publishes exactly those; called only when something changed.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="folder">The build output folder.</param>
    /// <param name="states">The comparison.</param>
    /// <param name="ids">The ids in the environment.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the web resources are published.</returns>
    public static async Task ApplyAsync(
        IOrganizationServiceAsync2 service,
        string folder,
        IReadOnlyList<WebResourceState> states,
        IReadOnlyDictionary<string, Guid> ids,
        CancellationToken cancellationToken)
    {
        var changed = states.Where(state => !state.IsCurrent).Select(state => state.Name).ToList();
        foreach (var name in changed)
        {
            var content = Convert.ToBase64String(await File.ReadAllBytesAsync(Path.Combine(folder, name), cancellationToken));
            await service.UpdateAsync(new Entity(Table.Table, ids[name]) { [Table.Content] = content }, cancellationToken);
        }

        await service.ExecuteAsync(new PublishXmlRequest { ParameterXml = PublishXml(changed.Select(name => ids[name])) }, cancellationToken);
    }

    /// <summary>Fails when web resources of the build do not exist in the environment.</summary>
    /// <param name="states">The comparison.</param>
    /// <exception cref="D365Exception">Web resources are missing (<see cref="AlmErrorKeys.WebResourceMissing"/>).</exception>
    public static void RequireExisting(IReadOnlyList<WebResourceState> states)
    {
        var missing = states.Where(state => state.RemoteHash is null).Select(state => state.Name).ToList();
        if (missing.Count > 0)
        {
            throw new D365Exception(AlmErrorKeys.WebResourceMissing, new TranslationArgument("names", string.Join(", ", missing)));
        }
    }

    /// <summary>The parameter of <c>PublishXml</c> for web resources.</summary>
    /// <param name="ids">The web resource ids.</param>
    /// <returns>The XML.</returns>
    public static string PublishXml(IEnumerable<Guid> ids) =>
        new XElement("importexportxml", new XElement("webresources", ids.Select(id => new XElement("webresource", id.ToString("B"))))).ToString(SaveOptions.DisableFormatting);

    private static async Task<Dictionary<string, Entity>> RetrieveAsync(IOrganizationServiceAsync2 service, List<string> names, CancellationToken cancellationToken)
    {
        var query = new QueryExpression(Table.Table) { ColumnSet = new ColumnSet(Table.Name, Table.Content) };
        query.Criteria.AddCondition(Table.Name, ConditionOperator.In, names.Cast<object>().ToArray());
        var rows = await service.RetrieveMultipleAsync(query, cancellationToken);
        return rows.Entities.ToDictionary(row => row.GetAttributeValue<string>(Table.Name), StringComparer.OrdinalIgnoreCase);
    }

    private static string RemoteHash(Entity row) => Hash(Convert.FromBase64String(row.GetAttributeValue<string>(Table.Content) ?? string.Empty));

    private static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
