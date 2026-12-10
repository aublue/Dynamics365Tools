// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>D365T003: reports requests for all columns.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ColumnSetAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.AllColumns);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        // Stryker disable once Statement : the analyzer is thread-safe; the call only changes scheduling, not results.
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var columnSet = context.Compilation.GetTypeByMetadataName(XrmTypeNames.ColumnSet);
        if (columnSet == null)
        // Stryker disable once Block : without the type the checker cannot match anything, so reporting stays silent either way.
        {
            // Stryker disable once Statement : without the type the checker cannot match anything, so reporting stays silent either way.
            return;
        }

        var checker = new Checker(columnSet);
        context.RegisterOperationAction(checker.AnalyzeCreation, OperationKind.ObjectCreation);
        context.RegisterOperationAction(checker.AnalyzeAssignment, OperationKind.SimpleAssignment);
    }

    private sealed class Checker(INamedTypeSymbol columnSet)
    {
        public void AnalyzeCreation(OperationAnalysisContext context)
        {
            var creation = (IObjectCreationOperation)context.Operation;
            if (AnalyzerHelpers.Same(creation.Type, columnSet)
                && creation.Arguments.Length == 1
                && AnalyzerHelpers.IsTrue(creation.Arguments[0].Value))
            {
                Report(context);
            }
        }

        public void AnalyzeAssignment(OperationAnalysisContext context)
        {
            var assignment = (ISimpleAssignmentOperation)context.Operation;
            if (assignment.Target is IPropertyReferenceOperation { Property.Name: "AllColumns" } target
                && AnalyzerHelpers.Same(target.Property.ContainingType, columnSet)
                && AnalyzerHelpers.IsTrue(assignment.Value))
            {
                Report(context);
            }
        }

        private static void Report(OperationAnalysisContext context) =>
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.AllColumns, context.Operation.Syntax.GetLocation()));
    }
}
