// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>D365T004: reports organization service calls inside loops.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceCallInLoopAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> ServiceMethods =
        ImmutableHashSet.Create("Create", "Update", "Delete", "Retrieve", "Execute");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.ServiceCallInLoop);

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
        var service = context.Compilation.GetTypeByMetadataName(XrmTypeNames.OrganizationService);
        if (service == null)
        // Stryker disable once Block : without the type the checker cannot match anything, so reporting stays silent either way.
        {
            // Stryker disable once Statement : without the type the checker cannot match anything, so reporting stays silent either way.
            return;
        }

        context.RegisterOperationAction(
            operationContext => Analyze(operationContext, service),
            OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol service)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (ServiceMethods.Contains(invocation.TargetMethod.Name)
            && AnalyzerHelpers.Implements(invocation.Instance?.Type, service)
            && IsRepeated(invocation))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ServiceCallInLoop, invocation.Syntax.GetLocation()));
        }
    }

    /// <summary>True when the operation runs on every iteration of an enclosing loop of the same method.</summary>
    private static bool IsRepeated(IOperation operation)
    {
        var child = operation;
        for (var parent = operation.Parent; parent != null && !IsBoundary(parent); parent = parent.Parent)
        {
            if (parent is ILoopOperation loop && RunsPerIteration(loop, child))
            {
                return true;
            }

            child = parent;
        }

        return false;
    }

    private static bool IsBoundary(IOperation operation) =>
        operation is IAnonymousFunctionOperation or ILocalFunctionOperation;

    /// <summary>The collection of a foreach and the initializers of a for loop are evaluated only once.</summary>
    private static bool RunsPerIteration(ILoopOperation loop, IOperation child) =>
        loop switch
        {
            IForEachLoopOperation forEach => forEach.Collection != child,
            IForLoopOperation forLoop => !forLoop.Before.Contains(child),
            _ => true,
        };
}
