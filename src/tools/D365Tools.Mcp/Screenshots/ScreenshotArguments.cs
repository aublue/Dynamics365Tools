// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using D365Tools.Browser.Capture;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Screenshots;

/// <summary>Reads the arguments of <c>capture_screenshot</c> into a capture request.</summary>
internal static class ScreenshotArguments
{
    public const int DefaultWidth = 1600;
    public const int DefaultHeight = 1000;
    public const int DefaultTimeout = 60;

    private static readonly Dictionary<string, TargetKind> Kinds = new(StringComparer.Ordinal)
    {
        ["form"] = TargetKind.Form,
        ["view"] = TargetKind.View,
        ["dashboard"] = TargetKind.Dashboard,
        ["webResource"] = TargetKind.WebResource,
        ["customPage"] = TargetKind.CustomPage,
        ["page"] = TargetKind.Page,
    };

    private static readonly Dictionary<string, CaptureScope> Scopes = new(StringComparer.Ordinal)
    {
        ["element"] = CaptureScope.Element,
        ["viewport"] = CaptureScope.Viewport,
        ["fullPage"] = CaptureScope.FullPage,
    };

    /// <summary>Reads the request; the mask lists only the given columns.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="settings">The settings (preview budget).</param>
    /// <returns>The request.</returns>
    public static CaptureRequest Read(ToolArguments arguments, McpSettings settings)
    {
        var target = Target(arguments);
        return new CaptureRequest
        {
            Target = target,
            Scope = Scope(arguments),
            Width = Number(arguments, "width", DefaultWidth, 640, 3840),
            Height = Number(arguments, "height", DefaultHeight, 480, 2160),
            Language = arguments.OptionalPositiveInt("language"),
            Timeout = TimeSpan.FromSeconds(Number(arguments, "timeoutSeconds", DefaultTimeout, 5, 300)),
            Mask = arguments.Has("mask") ? arguments.RequiredStrings("mask") : [],
            HideNotifications = !arguments.Flag("showNotifications"),
            PreviewBytes = settings.ScreenshotBudget,
        };
    }

    private static CaptureTarget Target(ToolArguments arguments) => new()
    {
        Kind = Kinds.TryGetValue(arguments.RequiredString("target"), out var kind) ? kind : throw ToolArguments.Invalid("target"),
        Table = arguments.OptionalString("table"),
        RecordId = Id(arguments, "id"),
        FormId = Id(arguments, "formId"),
        ViewId = Id(arguments, "viewId"),
        DashboardId = Id(arguments, "dashboardId"),
        AppId = Id(arguments, "appId"),
        WebResource = arguments.OptionalString("webResource"),
        PageName = arguments.OptionalString("pageName"),
        Parameters = Parameters(arguments),
        Tab = arguments.OptionalString("tab"),
        Section = arguments.OptionalString("section"),
        Control = arguments.OptionalString("control"),
        CommandBar = arguments.Flag("commandBar"),
    };

    private static CaptureScope Scope(ToolArguments arguments) =>
        arguments.OptionalString("scope") is { } text
            ? Scopes.TryGetValue(text, out var scope) ? scope : throw ToolArguments.Invalid("scope")
            : CaptureScope.Element;

    private static Guid? Id(ToolArguments arguments, string name) => arguments.Has(name) ? arguments.RequiredGuid(name) : null;

    private static int Number(ToolArguments arguments, string name, int fallback, int minimum, int maximum) =>
        arguments.OptionalPositiveInt(name) is { } value
            ? value >= minimum && value <= maximum ? value : throw ToolArguments.Invalid(name)
            : fallback;

    private static Dictionary<string, string>? Parameters(ToolArguments arguments)
    {
        if (!arguments.Has("parameters"))
        {
            return null;
        }

        return arguments.RequiredObject("parameters").EnumerateObject().ToDictionary(
            property => property.Name,
            property => property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : throw ToolArguments.Invalid("parameters"),
            StringComparer.Ordinal);
    }
}
