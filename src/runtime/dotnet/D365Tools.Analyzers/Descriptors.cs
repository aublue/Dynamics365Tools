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

    /// <summary>D365T007: asynchronous step outside the post-operation stage.</summary>
    public static readonly DiagnosticDescriptor AsyncStepStage = Create(
        "D365T007",
        "Asynchronous steps run in PostOperation only",
        "The asynchronous step {0} is not in the PostOperation stage. Use PluginStage.PostOperation, or make the step synchronous.",
        DiagnosticSeverity.Error);

    /// <summary>D365T008: filtering attributes on a step that is not an update.</summary>
    public static readonly DiagnosticDescriptor FilteringAttributesOnlyForUpdate = Create(
        "D365T008",
        "Filtering attributes apply to Update steps only",
        "The step {0} declares filtering attributes, which the platform only applies to the Update message. Remove FilteringAttributes, or register the step for Update.",
        DiagnosticSeverity.Error);

    /// <summary>D365T009: entity image the platform does not provide for the step.</summary>
    public static readonly DiagnosticDescriptor ImageNotAvailable = Create(
        "D365T009",
        "Entity image is not available for the step",
        "The image '{0}' is not available for the step {1}: Create has no pre-image, Delete has no post-image, and post-images exist in PostOperation only. Change the image type, or bind the image to another step with Step.",
        DiagnosticSeverity.Error);

    /// <summary>D365T010: table-bound message without a table.</summary>
    public static readonly DiagnosticDescriptor StepTableRequired = Create(
        "D365T010",
        "Step needs a table",
        "The message {0} works on table rows, so its step needs a table. Pass the logical name from the generated early-bound class, for example Account.EntityLogicalName.",
        DiagnosticSeverity.Error);

    /// <summary>D365T011: the same step declared twice.</summary>
    public static readonly DiagnosticDescriptor DuplicateStep = Create(
        "D365T011",
        "Step is declared twice",
        "The step {0} is declared more than once on this class. Remove the duplicate; one class has at most one step per message, table and stage.",
        DiagnosticSeverity.Error);

    /// <summary>D365T012: step options that contradict each other.</summary>
    public static readonly DiagnosticDescriptor InconsistentStepOptions = Create(
        "D365T012",
        "Step options are inconsistent",
        "The step {0} is inconsistent: {1}",
        DiagnosticSeverity.Error);

    /// <summary>D365T013: image declaration that cannot be registered.</summary>
    public static readonly DiagnosticDescriptor InvalidImage = Create(
        "D365T013",
        "Image declaration is invalid",
        "The image '{0}' is invalid: {1}",
        DiagnosticSeverity.Error);

    /// <summary>D365T014: registration attributes on a class that is not a plug-in.</summary>
    public static readonly DiagnosticDescriptor RegistrationOnNonPlugin = Create(
        "D365T014",
        "Registration attributes belong on plug-in classes",
        "{0} declares a plug-in registration but does not implement IPlugin. Derive the class from PluginBase, or remove the registration attributes.",
        DiagnosticSeverity.Error);

    /// <summary>D365T015: plug-in class the registration check generator cannot attach to.</summary>
    public static readonly DiagnosticDescriptor PluginNotPartial = Create(
        "D365T015",
        "Plug-in classes with registration attributes must be partial",
        "{0} declares plug-in steps, so its registration check is generated into the class. Declare it, and every class it is nested in, as a non-generic partial class.",
        DiagnosticSeverity.Error);

    private static DiagnosticDescriptor Create(string id, string title, string message, DiagnosticSeverity severity) =>
        new DiagnosticDescriptor(id, title, message, Category, severity, isEnabledByDefault: true);
}
