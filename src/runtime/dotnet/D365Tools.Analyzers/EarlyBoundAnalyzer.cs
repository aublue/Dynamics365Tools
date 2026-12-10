// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>D365T001: reports late-bound entity access with string literals.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EarlyBoundAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> LateBoundMethods =
        ImmutableHashSet.Create("GetAttributeValue", "SetAttributeValue", "Contains");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.LateBoundAccess);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var entity = context.Compilation.GetTypeByMetadataName(XrmTypeNames.Entity);
        if (entity == null)
        {
            return;
        }

        var checker = new Checker(entity, context.Compilation.GetTypeByMetadataName(XrmTypeNames.AttributeCollection));
        context.RegisterOperationAction(checker.AnalyzeProperty, OperationKind.PropertyReference);
        context.RegisterOperationAction(checker.AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(checker.AnalyzeCreation, OperationKind.ObjectCreation);
    }

    private sealed class Checker(INamedTypeSymbol entity, INamedTypeSymbol? attributes)
    {
        public void AnalyzeProperty(OperationAnalysisContext context)
        {
            var property = (IPropertyReferenceOperation)context.Operation;
            // Only indexers have arguments, so a literal key identifies an indexer access.
            if (IsEntityLike(property.Instance?.Type)
                && AnalyzerHelpers.HasLiteralKey(property.Arguments))
            {
                Report(context);
            }
        }

        public void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            if (LateBoundMethods.Contains(invocation.TargetMethod.Name)
                && IsEntityLike(invocation.Instance?.Type)
                && AnalyzerHelpers.HasLiteralKey(invocation.Arguments))
            {
                Report(context);
            }
        }

        public void AnalyzeCreation(OperationAnalysisContext context)
        {
            var creation = (IObjectCreationOperation)context.Operation;
            if (AnalyzerHelpers.Same(creation.Type, entity) && AnalyzerHelpers.HasLiteralKey(creation.Arguments))
            {
                Report(context);
            }
        }

        private bool IsEntityLike(ITypeSymbol? type) =>
            AnalyzerHelpers.IsOrDerivesFrom(type, entity) || AnalyzerHelpers.Same(type, attributes);

        private static void Report(OperationAnalysisContext context) =>
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.LateBoundAccess, context.Operation.Syntax.GetLocation()));
    }
}
