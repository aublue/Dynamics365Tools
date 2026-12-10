// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>A request parameter or response property of a custom API.</summary>
/// <param name="Name">The unique name, also the name of the early-bound constant.</param>
/// <param name="Type">The type name as written in the snapshot, for example <c>entityReference</c>.</param>
/// <param name="IsOptional">Whether the parameter is optional.</param>
/// <param name="Table">The table logical name of a fixed table.</param>
internal sealed record ApiMember(string Name, string Type, bool IsOptional, string? Table);

/// <summary>A custom API as the metadata snapshot describes it.</summary>
/// <param name="UniqueName">The unique name.</param>
/// <param name="BindingType">The binding type: <c>global</c>, <c>entity</c> or <c>entityCollection</c>.</param>
/// <param name="BoundTable">The bound table logical name, if bound.</param>
/// <param name="IsFunction">Whether the API is a function.</param>
/// <param name="Request">The request parameters.</param>
/// <param name="Response">The response properties.</param>
internal sealed record ApiSnapshot(
    string UniqueName,
    string BindingType,
    string? BoundTable,
    bool IsFunction,
    IReadOnlyList<ApiMember> Request,
    IReadOnlyList<ApiMember> Response);

/// <summary>Reads what the scaffolds need from the metadata snapshot (the early-bound source of truth).</summary>
internal static class Snapshots
{
    /// <summary>Gets the schema name, which is the name of the early-bound class, of a configured table.</summary>
    /// <param name="project">The project.</param>
    /// <param name="logicalName">The table logical name.</param>
    /// <returns>The schema name.</returns>
    public static string TableClassName(ProjectContext project, string logicalName)
    {
        var config = project.RequireEarlyBound();
        if (!config.Tables.Contains(logicalName))
        {
            throw new D365Exception(ScaffoldErrorKeys.TableNotConfigured, new TranslationArgument("table", logicalName));
        }

        var path = config.Snapshot + "/tables/" + logicalName + ".json";
        return ReadSchemaName(project, path) ?? throw new D365Exception(
            ScaffoldErrorKeys.TableSnapshotInvalid,
            new TranslationArgument("table", logicalName),
            new TranslationArgument("path", path));
    }

    /// <summary>Gets a configured custom API from the snapshot.</summary>
    /// <param name="project">The project.</param>
    /// <param name="uniqueName">The unique name.</param>
    /// <returns>The API.</returns>
    public static ApiSnapshot CustomApi(ProjectContext project, string uniqueName)
    {
        var config = project.RequireEarlyBound();
        if (!config.CustomApis.Contains(uniqueName))
        {
            throw new D365Exception(ScaffoldErrorKeys.CustomApiNotConfigured, new TranslationArgument("name", uniqueName));
        }

        var path = config.Snapshot + "/customapis.json";
        return FindApi(project, path, uniqueName) ?? throw new D365Exception(
            ScaffoldErrorKeys.CustomApiNotInSnapshot,
            new TranslationArgument("name", uniqueName),
            new TranslationArgument("path", path));
    }

    private static string? ReadSchemaName(ProjectContext project, string path)
    {
        if (!project.Files.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(project.Files.ReadAllText(path));
        return document.RootElement.TryGetProperty("schemaName", out var name) ? name.GetString() : null;
    }

    private static ApiSnapshot? FindApi(ProjectContext project, string path, string uniqueName)
    {
        if (!project.Files.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(project.Files.ReadAllText(path));
        return document.RootElement.GetProperty("customApis").EnumerateArray()
            .Where(api => api.GetProperty("uniqueName").GetString() == uniqueName)
            .Select(Read)
            .FirstOrDefault();
    }

    private static ApiSnapshot Read(JsonElement api) => new(
        api.GetProperty("uniqueName").GetString()!,
        api.GetProperty("bindingType").GetString()!,
        Optional(api, "boundTable"),
        api.GetProperty("isFunction").GetBoolean(),
        Members(api, "requestParameters"),
        Members(api, "responseProperties"));

    private static List<ApiMember> Members(JsonElement api, string name) =>
        api.GetProperty(name).EnumerateArray()
            .Select(member => new ApiMember(
                member.GetProperty("uniqueName").GetString()!,
                member.GetProperty("type").GetString()!,
                member.TryGetProperty("isOptional", out var optional) && optional.GetBoolean(),
                Optional(member, "table")))
            .ToList();

    private static string? Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;
}
