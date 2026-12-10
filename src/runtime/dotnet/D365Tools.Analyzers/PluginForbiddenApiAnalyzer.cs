// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>D365T006: reports Thread.Sleep, Task.Run, async void and new HttpClient() in plug-in classes.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PluginForbiddenApiAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.ForbiddenPluginApi);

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
        var plugin = context.Compilation.GetTypeByMetadataName(XrmTypeNames.Plugin);
        if (plugin == null)
        // Stryker disable once Block : without the type the checker cannot match anything, so reporting stays silent either way.
        {
            // Stryker disable once Statement : without the type the checker cannot match anything, so reporting stays silent either way.
            return;
        }

        var checker = new Checker(
            plugin,
            context.Compilation.GetTypeByMetadataName("System.Threading.Thread"),
            context.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task"),
            context.Compilation.GetTypeByMetadataName("System.Net.Http.HttpClient"));
        context.RegisterOperationAction(checker.AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(checker.AnalyzeCreation, OperationKind.ObjectCreation);
        context.RegisterSymbolAction(checker.AnalyzeMethod, SymbolKind.Method);
    }

    private sealed class Checker(
        INamedTypeSymbol plugin,
        INamedTypeSymbol? thread,
        INamedTypeSymbol? task,
        INamedTypeSymbol? httpClient)
    {
        public void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var method = ((IInvocationOperation)context.Operation).TargetMethod;
            var isForbidden =
                (AnalyzerHelpers.Same(method.ContainingType, thread) && method.Name == "Sleep")
                || (AnalyzerHelpers.Same(method.ContainingType, task) && method.Name == "Run");
            if (isForbidden && AnalyzerHelpers.Implements(context.ContainingSymbol.ContainingType, plugin))
            {
                Report(context.ReportDiagnostic, context.Operation.Syntax.GetLocation(), method.ContainingType.Name + "." + method.Name);
            }
        }

        public void AnalyzeCreation(OperationAnalysisContext context)
        {
            var creation = (IObjectCreationOperation)context.Operation;
            if (AnalyzerHelpers.Same(creation.Type, httpClient)
                && AnalyzerHelpers.Implements(context.ContainingSymbol.ContainingType, plugin))
            {
                Report(context.ReportDiagnostic, creation.Syntax.GetLocation(), "new HttpClient()");
            }
        }

        public void AnalyzeMethod(SymbolAnalysisContext context)
        {
            var method = (IMethodSymbol)context.Symbol;
            if (method.IsAsync && method.ReturnsVoid && AnalyzerHelpers.Implements(method.ContainingType, plugin))
            {
                Report(context.ReportDiagnostic, method.Locations[0], "async void");
            }
        }

        private static void Report(System.Action<Diagnostic> report, Location location, string api) =>
            report(Diagnostic.Create(Descriptors.ForbiddenPluginApi, location, api));
    }
}
