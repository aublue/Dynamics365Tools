// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using D365Tools.Browser.Capture;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Screenshots;

/// <summary>
/// File names of saved screenshots. A derived name only depends on the target, language and viewport, so capturing
/// the same thing again replaces the file and the repository shows the change as a diff of one image.
/// </summary>
internal static partial class ScreenshotNames
{
    /// <summary>The longest name.</summary>
    public const int MaxLength = 100;

    private static readonly Dictionary<TargetKind, string> KindNames = new()
    {
        [TargetKind.Form] = "form",
        [TargetKind.View] = "view",
        [TargetKind.Dashboard] = "dashboard",
        [TargetKind.WebResource] = "web-resource",
        [TargetKind.CustomPage] = "custom-page",
        [TargetKind.Page] = "page",
    };

    private static readonly Dictionary<CaptureScope, string> ScopeNames = new()
    {
        [CaptureScope.Viewport] = "viewport",
        [CaptureScope.FullPage] = "full-page",
    };

    /// <summary>Checks a given name.</summary>
    /// <param name="name">The name without extension.</param>
    /// <returns>The name.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The name is not lowercase letters, digits, <c>-</c> and <c>_</c>.</exception>
    public static string Check(string name) => Valid().IsMatch(name) ? name : throw ToolArguments.Invalid("name");

    /// <summary>Derives the name of a request.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The name.</returns>
    public static string Derive(CaptureRequest request)
    {
        var target = request.Target;
        var parts = new List<string?>
        {
            KindNames[target.Kind],
            target.Table,
            Short(target.FormId),
            Record(target),
            Short(target.ViewId),
            Short(target.DashboardId),
            target.WebResource,
            target.PageName,
            target.Parameters is { } parameters ? Hash(string.Join('&', parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + "=" + pair.Value))) : null,
            Labelled("tab", target.Tab),
            Labelled("section", target.Section),
            Labelled("control", target.Control),
            target.CommandBar ? "command-bar" : null,
            ScopeNames.GetValueOrDefault(request.Scope),
            request.Language?.ToString(CultureInfo.InvariantCulture),
            Viewport(request),
        };
        return Shorten(Clean(string.Join('-', parts.Where(part => part is not null))));
    }

    private static string? Record(CaptureTarget target) =>
        target.Kind != TargetKind.Form ? null : target.RecordId is { } id ? "record-" + Short(id) : "new";

    private static string? Labelled(string label, string? value) => value is null ? null : label + "-" + value;

    private static string? Viewport(CaptureRequest request) =>
        request.Width == ScreenshotArguments.DefaultWidth && request.Height == ScreenshotArguments.DefaultHeight
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{request.Width}x{request.Height}");

    private static string? Short(Guid? id) => id?.ToString()[..8];

    private static string Clean(string text) => Dashes().Replace(Invalid().Replace(text.ToLowerInvariant(), "-"), "-").Trim('-');

    private static string Shorten(string name) =>
        name.Length <= MaxLength ? name : name[..(MaxLength - 9)].TrimEnd('-') + "-" + Hash(name);

    private static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex Valid();

    [GeneratedRegex("[^a-z0-9_-]", RegexOptions.CultureInvariant)]
    private static partial Regex Invalid();

    [GeneratedRegex("-{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Dashes();
}
