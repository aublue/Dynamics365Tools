// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>D365T002: reports literal access to the plug-in input parameters and entity images.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PluginContextAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.ContextLiteralAccess);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var parameters = context.Compilation.GetTypeByMetadataName(XrmTypeNames.ParameterCollection);
        var images = context.Compilation.GetTypeByMetadataName(XrmTypeNames.EntityImageCollection);
        if (parameters == null || images == null)
        {
            return;
        }

        var checker = new Checker(parameters, images);
        context.RegisterOperationAction(checker.AnalyzeProperty, OperationKind.PropertyReference);
    }

    private sealed class Checker(INamedTypeSymbol parameters, INamedTypeSymbol images)
    {
        public void AnalyzeProperty(OperationAnalysisContext context)
        {
            var property = (IPropertyReferenceOperation)context.Operation;
            // Only indexers have arguments, so a literal key identifies an indexer access.
            if (IsContextCollection(property.Instance)
                && AnalyzerHelpers.HasLiteralKey(property.Arguments))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ContextLiteralAccess, property.Syntax.GetLocation()));
            }
        }

        private bool IsContextCollection(IOperation? instance) =>
            AnalyzerHelpers.Same(instance?.Type, images)
            || (AnalyzerHelpers.Same(instance?.Type, parameters)
                && instance is IPropertyReferenceOperation { Property.Name: "InputParameters" });
    }
}
