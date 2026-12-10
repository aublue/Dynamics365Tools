// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace D365Tools.Analyzers.Registration;

/// <summary>
/// Base of the analyzers that check the registration attributes (<c>[PluginStep]</c>, <c>[PluginImage]</c>,
/// <c>[CustomApi]</c>) of a class. Each derived analyzer owns one rule.
/// </summary>
public abstract class RegistrationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        // Stryker disable once Statement : the analyzer is thread-safe; the call only changes scheduling, not results.
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeSymbol, SymbolKind.NamedType);
    }

    internal abstract void Analyze(RegistrationModel model, SymbolAnalysisContext context);

    private void AnalyzeSymbol(SymbolAnalysisContext context)
    {
        var model = RegistrationModel.Read((INamedTypeSymbol)context.Symbol);
        if (!model.IsEmpty)
        {
            Analyze(model, context);
        }
    }
}

/// <summary>D365T007: reports asynchronous steps outside the post-operation stage.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncStepStageAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.AsyncStepStage);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var step in model.Steps.Where(s => s.Mode == RegistrationNames.Asynchronous && s.Stage != RegistrationNames.PostOperation))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.AsyncStepStage, step.Location, step.Describe()));
        }
    }
}

/// <summary>D365T008: reports filtering attributes on steps for other messages than Update.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FilteringAttributesAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.FilteringAttributesOnlyForUpdate);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var step in model.Steps.Where(s => s.FilteringCount > 0 && s.Message != RegistrationNames.Update))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.FilteringAttributesOnlyForUpdate, step.Location, step.Describe()));
        }
    }
}

/// <summary>D365T009: reports images the platform does not provide for a step.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ImageAvailabilityAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.ImageNotAvailable);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var step in model.Steps)
        {
            foreach (var image in model.Images.Where(image => image.AppliesTo(step) && !IsAvailable(image, step)))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ImageNotAvailable, image.Location, image.Name, step.Describe()));
            }
        }
    }

    private static bool IsAvailable(ImageDeclaration image, StepDeclaration step) =>
        !(image.HasPre && step.Message == RegistrationNames.Create)
        && !(image.HasPost && (step.Message == RegistrationNames.Delete || step.Stage != RegistrationNames.PostOperation));
}

/// <summary>D365T010: reports steps for table-bound messages without a table.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StepTableAnalyzer : RegistrationAnalyzer
{
    /// <summary>The platform messages of <c>PluginMessage</c> that always work on rows of one table.</summary>
    private static readonly ImmutableHashSet<string> _tableBound = ImmutableHashSet.Create(
        "Assign",
        "Create",
        "Delete",
        "GrantAccess",
        "Merge",
        "ModifyAccess",
        "Retrieve",
        "RetrieveMultiple",
        "RevokeAccess",
        "SetState",
        "SetStateDynamicEntity",
        "Update",
        "Upsert");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.StepTableRequired);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var step in model.Steps.Where(s => string.IsNullOrEmpty(s.Table) && s.Message != null && _tableBound.Contains(s.Message)))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.StepTableRequired, step.Location, step.Message));
        }
    }
}

/// <summary>D365T011: reports a step declared twice on the same class.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DuplicateStepAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.DuplicateStep);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        var seen = new HashSet<(string?, string?, int)>();
        foreach (var step in model.Steps.Where(s => !seen.Add(s.Identity)))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.DuplicateStep, step.Location, step.Describe()));
        }
    }
}

/// <summary>D365T012: reports step options that contradict each other.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StepOptionsAnalyzer : RegistrationAnalyzer
{
    internal const string AutoDelete = "AsyncAutoDelete applies to asynchronous steps only. Remove it, or use PluginMode.Asynchronous.";
    internal const string UserKeyMissing = "RunAs = PluginRunAs.User needs RunAsUserKey. Set the key of the user; it is resolved per environment.";
    internal const string UserKeyUnused = "RunAsUserKey is only used with RunAs = PluginRunAs.User. Set RunAs, or remove the key.";
    internal const string MainOperation = "MainOperation belongs to the plug-in of a custom API. Declare the API with [CustomApi], and use PreValidation, PreOperation or PostOperation for steps.";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.InconsistentStepOptions);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var step in model.Steps)
        {
            foreach (var problem in Problems(step))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.InconsistentStepOptions, step.Location, step.Describe(), problem));
            }
        }
    }

    private static IEnumerable<string> Problems(StepDeclaration step)
    {
        var isUser = step.RunAs == RegistrationNames.RunAsUser;
        var hasKey = !string.IsNullOrEmpty(step.RunAsUserKey);
        return new[]
        {
            (step.AsyncAutoDelete && step.Mode != RegistrationNames.Asynchronous, AutoDelete),
            (isUser && !hasKey, UserKeyMissing),
            (!isUser && hasKey, UserKeyUnused),
            (step.Stage == RegistrationNames.MainOperation, MainOperation),
        }.Where(check => check.Item1).Select(check => check.Item2);
    }
}

/// <summary>D365T013: reports images that name an unknown step or list no columns.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ImageDeclarationAnalyzer : RegistrationAnalyzer
{
    internal const string UnknownStep = "Step names no [PluginStep] of this class. Use the Name of one of its steps, or remove Step to apply the image to every step.";
    internal const string NoColumns = "it lists no columns, so the platform would copy every column. List the needed columns from the generated Fields constants.";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.InvalidImage);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        foreach (var image in model.Images)
        {
            if (image.Step != null && !model.Steps.Any(step => step.Name == image.Step))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.InvalidImage, image.Location, image.Name, UnknownStep));
            }

            if (image.AttributeCount == 0)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.InvalidImage, image.Location, image.Name, NoColumns));
            }
        }
    }
}

/// <summary>D365T014: reports registration attributes on classes that do not implement <c>IPlugin</c>.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RegistrationTargetAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.RegistrationOnNonPlugin);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        if (!model.Type.AllInterfaces.Any(candidate => candidate.ToDisplayString() == XrmTypeNames.Plugin))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.RegistrationOnNonPlugin, model.Type.Locations[0], model.Type.Name));
        }
    }
}

/// <summary>D365T015: reports plug-in classes with steps that the registration check generator cannot attach to.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PartialPluginAnalyzer : RegistrationAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.PluginNotPartial);

    internal override void Analyze(RegistrationModel model, SymbolAnalysisContext context)
    {
        if (model.HasSteps && CheckTarget.DerivesFromPluginBase(model.Type) && !CheckTarget.IsAttachable(model.Type))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.PluginNotPartial, model.Type.Locations[0], model.Type.Name));
        }
    }
}
