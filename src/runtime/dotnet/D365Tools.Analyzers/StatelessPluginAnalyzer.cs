// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace D365Tools.Analyzers;

/// <summary>D365T005: reports mutable static fields in plug-in classes.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StatelessPluginAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.StaticMutableField);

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

        context.RegisterSymbolAction(symbolContext => Analyze(symbolContext, plugin), SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol plugin)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || !AnalyzerHelpers.Implements(type, plugin))
        {
            return;
        }

        foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(IsMutableStatic))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.StaticMutableField, field.Locations[0]));
        }
    }

    private static bool IsMutableStatic(IFieldSymbol field) => field.IsStatic && !field.IsReadOnly && !field.IsConst;
}
