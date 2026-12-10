// SPDX-License-Identifier: MIT

using Microsoft.CodeAnalysis;

namespace D365Tools.Analyzers;

/// <summary>The diagnostics reported by the analyzers. Every message names the fix.</summary>
internal static class Descriptors
{
    private const string Category = "Dataverse";

    /// <summary>D365T001: late-bound access with a string literal.</summary>
    public static readonly DiagnosticDescriptor LateBoundAccess = Create(
        "D365T001",
        "Use early-bound access instead of string literals",
        "Do not address Dataverse tables or columns with a string literal. Use the generated early-bound properties, or the constants of the generated Fields classes.",
        DiagnosticSeverity.Error);

    /// <summary>D365T002: literal access to the plug-in context parameters and images.</summary>
    public static readonly DiagnosticDescriptor ContextLiteralAccess = Create(
        "D365T002",
        "Use the typed context extensions",
        "Do not read InputParameters or entity images with a string literal. Use the GetTarget<T>(), GetPreImage<T>() and GetPostImage<T>() extension methods.",
        DiagnosticSeverity.Error);

    /// <summary>D365T003: retrieving all columns.</summary>
    public static readonly DiagnosticDescriptor AllColumns = Create(
        "D365T003",
        "Request explicit columns",
        "Do not retrieve all columns. Pass a ColumnSet with the explicit columns that are needed, using the generated Fields constants.",
        DiagnosticSeverity.Error);

    /// <summary>D365T004: organization service call inside a loop.</summary>
    public static readonly DiagnosticDescriptor ServiceCallInLoop = Create(
        "D365T004",
        "Do not call the organization service inside a loop",
        "Do not call the organization service inside a loop. Restructure the code to use one query, or batch the requests (for example with ExecuteMultipleRequest outside plug-ins).",
        DiagnosticSeverity.Warning);

    /// <summary>D365T005: static mutable state in a plug-in.</summary>
    public static readonly DiagnosticDescriptor StaticMutableField = Create(
        "D365T005",
        "Plug-ins must be stateless",
        "Do not keep mutable static state in a plug-in. Make the field readonly and immutable, or create the state per execution.",
        DiagnosticSeverity.Error);

    /// <summary>D365T006: API that is not allowed in plug-ins.</summary>
    public static readonly DiagnosticDescriptor ForbiddenPluginApi = Create(
        "D365T006",
        "API is not allowed in plug-ins",
        "{0} must not be used in a plug-in. Plug-ins run synchronously inside the time-limited sandbox: remove the blocking or background work, and move external calls to a Custom API, a service endpoint or an asynchronous process.",
        DiagnosticSeverity.Error);

    private static DiagnosticDescriptor Create(string id, string title, string message, DiagnosticSeverity severity) =>
        new DiagnosticDescriptor(id, title, message, Category, severity, isEnabledByDefault: true);
}
