// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using D365Tools.Browser.Capture;

namespace D365Tools.Mcp.Screenshots;

/// <summary>
/// The metadata file next to a saved screenshot: what was captured, from which environment (profile name, host and
/// organization, never credentials or a full URL with secrets), at which solution versions and commit, when, and how.
/// </summary>
internal static class ScreenshotMetadata
{
    /// <summary>Builds the metadata.</summary>
    /// <param name="name">The file name without extension.</param>
    /// <param name="request">The request as captured (with the final mask).</param>
    /// <param name="result">The screenshot.</param>
    /// <param name="access">The profile and the clock.</param>
    /// <param name="solutions">The solution versions, if asked for.</param>
    /// <param name="commit">The commit of the working tree, if known.</param>
    /// <returns>The metadata.</returns>
    public static JsonObject Create(string name, CaptureRequest request, CaptureResult result, ScreenshotAccess access, JsonArray? solutions, string? commit)
    {
        var url = access.Profile.EnvironmentUrl;
        return new JsonObject
        {
            ["name"] = name,
            ["target"] = Target(request.Target),
            ["url"] = result.RelativeUrl,
            ["environment"] = new JsonObject
            {
                ["profile"] = access.Profile.Name,
                ["type"] = access.Profile.EnvironmentType.ToString().ToLowerInvariant(),
                ["host"] = url.Host,
                ["organization"] = Organization(url),
            },
            ["solutions"] = solutions,
            ["commit"] = commit,
            ["capturedAt"] = access.Time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["viewport"] = new JsonObject { ["width"] = request.Width, ["height"] = request.Height },
            ["scope"] = request.Scope.ToString(),
            ["language"] = request.Language,
            ["image"] = new JsonObject { ["width"] = result.Width, ["height"] = result.Height },
            ["masked"] = new JsonArray([.. request.Mask.Select(column => (JsonNode)column)]),
            ["stable"] = result.Stable,
        };
    }

    /// <summary>The organization: the first path segment of an on-premises URL, otherwise the first label of the host.</summary>
    /// <param name="url">The environment URL.</param>
    /// <returns>The organization name.</returns>
    public static string Organization(Uri url) =>
        url.Segments.Skip(1).FirstOrDefault()?.TrimEnd('/') is { Length: > 0 } segment ? segment : url.Host.Split('.')[0];

    private static JsonObject Target(CaptureTarget target)
    {
        var node = new JsonObject { ["kind"] = target.Kind.ToString() };
        Add(node, "table", target.Table);
        Add(node, "recordId", target.RecordId?.ToString());
        Add(node, "formId", target.FormId?.ToString());
        Add(node, "viewId", target.ViewId?.ToString());
        Add(node, "dashboardId", target.DashboardId?.ToString());
        Add(node, "appId", target.AppId?.ToString());
        Add(node, "webResource", target.WebResource);
        Add(node, "pageName", target.PageName);
        Add(node, "tab", target.Tab);
        Add(node, "section", target.Section);
        Add(node, "control", target.Control);
        if (target.CommandBar)
        {
            node["commandBar"] = true;
        }

        return node;
    }

    private static void Add(JsonObject node, string name, string? value)
    {
        if (value is not null)
        {
            node[name] = value;
        }
    }
}
