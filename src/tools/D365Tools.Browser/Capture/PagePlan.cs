// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Browser.Capture;

/// <summary>Where a page is and how to find its parts: the URL relative to the environment and CSS selectors.</summary>
/// <param name="RelativeUrl">The URL relative to the environment URL (<c>main.aspx?...</c>); never absolute.</param>
/// <param name="ReadySelector">An element that is visible once the page has rendered.</param>
/// <param name="TabSelector">The tab header to click first, if any.</param>
/// <param name="ElementSelector">The element to crop the image to, if any.</param>
public sealed record PagePlan(string RelativeUrl, string ReadySelector, string? TabSelector, string? ElementSelector)
{
    /// <summary>The selector of the command bar of the page (not the one of the top bar).</summary>
    public const string CommandBarSelector = "ul[data-id='CommandBar']:not([data-id='topBar'] *)";

    /// <summary>The selector of the notification banner below the top bar.</summary>
    public const string NotificationSelector = "[data-id='notificationWrapper']";

    private const string TopBar = "[data-id='topBar']";
    private const string Main = "main.aspx?forceUCI=1";

    private static readonly Regex Name = new("^[A-Za-z0-9_.{}-]{1,128}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex WebResourceName = new("^[A-Za-z0-9_][A-Za-z0-9_./-]{0,255}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex ParameterName = new("^[A-Za-z][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Dictionary<TargetKind, Func<CaptureTarget, PagePlan>> Builders = new()
    {
        [TargetKind.Form] = ForForm,
        [TargetKind.View] = ForView,
        [TargetKind.Dashboard] = ForDashboard,
        [TargetKind.WebResource] = ForWebResource,
        [TargetKind.CustomPage] = ForCustomPage,
        [TargetKind.Page] = ForPage,
    };

    /// <summary>Plans the page of a target, after checking every name, id and option.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.TargetInvalid"/> or <see cref="BrowserErrorKeys.TargetPartUnsupported"/>.</exception>
    public static PagePlan Create(CaptureTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Kind != TargetKind.Form)
        {
            Refuse(target, "tab", target.Tab);
            Refuse(target, "section", target.Section);
            Refuse(target, "control", target.Control);
            Refuse(target, "recordId", target.RecordId);
            Refuse(target, "formId", target.FormId);
        }

        return Builders[target.Kind](target);
    }

    /// <summary>Checks a logical name, control, section or tab name, so it can go into a selector and a URL.</summary>
    /// <param name="part">The name of the part, for the error.</param>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.TargetInvalid"/>.</exception>
    public static string CheckName(string part, string? value) =>
        value is not null && Name.IsMatch(value) ? value : throw Invalid(part, value);

    private static PagePlan ForForm(CaptureTarget target)
    {
        var url = Main + "&pagetype=entityrecord&etn=" + CheckName("table", target.Table) + Id("id", target.RecordId) + Id("formid", target.FormId);
        var tab = target.Tab is null ? null : "[data-id='tablist-" + CheckName("tab", target.Tab) + "']";
        return new PagePlan(App(url, target), "[data-id='editFormRoot'] [data-id^='tablist-']", tab, FormElement(target));
    }

    // The smallest part that is named wins: control, section, tab panel; the command bar replaces them.
    private static string? FormElement(CaptureTarget target)
    {
        if (target.CommandBar)
        {
            return CommandBarSelector;
        }

        if (target.Control is not null)
        {
            var control = CheckName("control", target.Control);
            return "[data-id='" + control + "-FieldSectionItemContainer'], [data-id='dataSetRoot_" + control + "'], [data-id='" + control + "']";
        }

        if (target.Section is not null)
        {
            return "section[data-id='" + CheckName("section", target.Section) + "']";
        }

        return target.Tab is null ? null : "[data-id='tabpanel-" + target.Tab + "']";
    }

    private static PagePlan ForView(CaptureTarget target)
    {
        var view = target.ViewId is { } id ? "&viewid=" + Text(id) + "&viewtype=1039" : string.Empty;
        var url = Main + "&pagetype=entitylist&etn=" + CheckName("table", target.Table) + view;
        return new PagePlan(App(url, target), "[data-id='data-set-body-container']", null, Bar(target));
    }

    private static PagePlan ForDashboard(CaptureTarget target)
    {
        var dashboard = target.DashboardId is { } id ? "&id=" + Text(id) + "&type=system" : string.Empty;
        NoTable(target);
        return new PagePlan(App(Main + "&pagetype=dashboard" + dashboard, target), "[data-id='DashboardView']", null, Bar(target));
    }

    private static PagePlan ForWebResource(CaptureTarget target)
    {
        var name = target.WebResource is { } value && WebResourceName.IsMatch(value) && !value.Contains("..", StringComparison.Ordinal)
            ? value
            : throw Invalid("webResource", target.WebResource);
        NoTable(target);
        var url = Main + "&pagetype=webresource&webresourceName=" + Uri.EscapeDataString(name);
        return new PagePlan(App(url, target), TopBar, null, Bar(target));
    }

    private static PagePlan ForCustomPage(CaptureTarget target)
    {
        NoTable(target);
        var url = Main + "&pagetype=custom&name=" + CheckName("pageName", target.PageName);
        return new PagePlan(App(url, target), TopBar, null, Bar(target));
    }

    private static PagePlan ForPage(CaptureTarget target)
    {
        var parameters = target.Parameters is { Count: > 0 } given ? given : throw Invalid("parameters", null);
        var query = string.Concat(parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(Parameter));
        return new PagePlan(App(Main + query, target), TopBar, null, Bar(target));
    }

    private static string Parameter(KeyValuePair<string, string> pair)
    {
        var known = pair.Key.Equals("forceUCI", StringComparison.OrdinalIgnoreCase) || pair.Key.Equals("appid", StringComparison.OrdinalIgnoreCase);
        return ParameterName.IsMatch(pair.Key) && !known
            ? "&" + pair.Key + "=" + Uri.EscapeDataString(pair.Value ?? string.Empty)
            : throw Invalid("parameters", pair.Key);
    }

    private static string? Bar(CaptureTarget target) => target.CommandBar ? CommandBarSelector : null;

    private static string App(string url, CaptureTarget target) => url + Id("appid", target.AppId);

    private static string Id(string name, Guid? id) => id is { } value ? "&" + name + "=" + Text(value) : string.Empty;

    private static string Text(Guid id) => id.ToString();

    private static void NoTable(CaptureTarget target) => Refuse(target, "table", target.Table);

    private static void Refuse(CaptureTarget target, string part, object? value)
    {
        if (value is not null)
        {
            throw new D365Exception(
                BrowserErrorKeys.TargetPartUnsupported,
                new TranslationArgument("part", part),
                new TranslationArgument("kind", target.Kind.ToString()));
        }
    }

    private static D365Exception Invalid(string part, string? value) =>
        new(BrowserErrorKeys.TargetInvalid, new TranslationArgument("part", part), new TranslationArgument("value", value ?? string.Empty));
}
