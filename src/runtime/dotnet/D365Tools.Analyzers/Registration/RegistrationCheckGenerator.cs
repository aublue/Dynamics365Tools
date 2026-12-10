// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace D365Tools.Analyzers.Registration;

/// <summary>
/// Generates the registration check of a plug-in (ADR 0017, ADR 0052): for every partial class deriving from
/// <c>PluginBase</c> with <c>[PluginStep]</c> or <c>[CustomApi]</c> attributes, an override of
/// <c>RegisteredSteps</c> that lists the declared steps with their images. <c>PluginBase</c> checks the execution
/// context against them before the plug-in logic runs. The output is C# 7.3 and depends only on the attributes.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RegistrationCheckGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var steps = Sources(context, RegistrationNames.StepAttribute);
        var apis = Sources(context, RegistrationNames.CustomApiAttribute);
        context.RegisterSourceOutput(steps.Combine(apis), static (output, pair) => Emit(output, pair.Left.AddRange(pair.Right)));
    }

    private static IncrementalValueProvider<ImmutableArray<(string HintName, string Text)?>> Sources(IncrementalGeneratorInitializationContext context, string attribute) =>
        context.SyntaxProvider
            .ForAttributeWithMetadataName(attribute, static (node, _) => node is ClassDeclarationSyntax, static (target, _) => Create(target))
            .Collect();

    private static (string HintName, string Text)? Create(GeneratorAttributeSyntaxContext target)
    {
        var type = (INamedTypeSymbol)target.TargetSymbol;
        if (!CheckTarget.DerivesFromPluginBase(type) || !CheckTarget.IsAttachable(type))
        {
            return null;
        }

        return RegistrationCheckWriter.Write(RegistrationModel.Read(type), target.SemanticModel.Compilation);
    }

    private static void Emit(SourceProductionContext output, ImmutableArray<(string HintName, string Text)?> sources)
    {
        // A class with several attributed declarations or with both kinds of attribute is found more than once.
        foreach (var source in sources.Where(source => source.HasValue).Select(source => source!.Value).Distinct())
        {
            output.AddSource(source.HintName, SourceText.From(source.Text, Encoding.UTF8));
        }
    }
}
