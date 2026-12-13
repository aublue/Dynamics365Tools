// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;

namespace D365Tools.Browser.Capture;

/// <summary>The kind of page a screenshot shows.</summary>
public enum TargetKind
{
    /// <summary>The main form of a record, or the form of a new record.</summary>
    Form,

    /// <summary>A view (grid) of a table.</summary>
    View,

    /// <summary>A dashboard.</summary>
    Dashboard,

    /// <summary>A web resource opened as a page.</summary>
    WebResource,

    /// <summary>A custom page (online only).</summary>
    CustomPage,

    /// <summary>Any page of <c>main.aspx</c> given by its query parameters.</summary>
    Page,
}

/// <summary>How much of the page goes into the image.</summary>
public enum CaptureScope
{
    /// <summary>The box of the selected element (tab, section, control or command bar).</summary>
    Element,

    /// <summary>The visible viewport.</summary>
    Viewport,

    /// <summary>The whole scrollable document.</summary>
    FullPage,
}

/// <summary>What to open and which part of it to show. Names are logical names, ids are GUIDs.</summary>
public sealed record CaptureTarget
{
    /// <summary>Gets the kind of page.</summary>
    public required TargetKind Kind { get; init; }

    /// <summary>Gets the table (forms and views).</summary>
    public string? Table { get; init; }

    /// <summary>Gets the record of a form; without it the form of a new record opens.</summary>
    public Guid? RecordId { get; init; }

    /// <summary>Gets the form to use instead of the user's default form.</summary>
    public Guid? FormId { get; init; }

    /// <summary>Gets the view to show instead of the default view.</summary>
    public Guid? ViewId { get; init; }

    /// <summary>Gets the dashboard to show instead of the default dashboard.</summary>
    public Guid? DashboardId { get; init; }

    /// <summary>Gets the model-driven app to open the page in.</summary>
    public Guid? AppId { get; init; }

    /// <summary>Gets the name of the web resource.</summary>
    public string? WebResource { get; init; }

    /// <summary>Gets the logical name of the custom page.</summary>
    public string? PageName { get; init; }

    /// <summary>Gets the query parameters of a generic page.</summary>
    public IReadOnlyDictionary<string, string>? Parameters { get; init; }

    /// <summary>Gets the tab of a form to select (and to capture, when nothing smaller is named).</summary>
    public string? Tab { get; init; }

    /// <summary>Gets the section of a form to capture.</summary>
    public string? Section { get; init; }

    /// <summary>Gets the control of a form to capture: a field, subgrid, PCF control or web resource control.</summary>
    public string? Control { get; init; }

    /// <summary>Gets a value indicating whether the command bar of the page is captured.</summary>
    public bool CommandBar { get; init; }
}
