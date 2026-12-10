// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace D365Tools.Analyzers.Registration;

/// <summary>
/// Decides whether the registration check generator can attach to a class: it derives from <c>PluginBase</c> (which
/// declares the overridden member), and it and every containing type are non-generic, partial classes.
/// </summary>
internal static class CheckTarget
{
    /// <summary>True when the type derives, directly or indirectly, from the runtime's <c>PluginBase</c>.</summary>
    public static bool DerivesFromPluginBase(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current != null; current = current.BaseType)
        {
            if (current.ToDisplayString() == RegistrationNames.PluginBase)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the generator can add a partial declaration of the type.</summary>
    public static bool IsAttachable(INamedTypeSymbol type) => Chain(type).All(IsPartialClass);

    /// <summary>The type and its containing types, outermost first.</summary>
    public static IReadOnlyList<INamedTypeSymbol> Chain(INamedTypeSymbol type)
    {
        var chain = new List<INamedTypeSymbol>();
        for (var current = type; current != null; current = current.ContainingType)
        {
            chain.Insert(0, current);
        }

        return chain;
    }

    private static bool IsPartialClass(INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Class
        && !type.IsRecord
        && type.TypeParameters.Length == 0
        && type.DeclaringSyntaxReferences.Any(reference =>
            reference.GetSyntax() is TypeDeclarationSyntax declaration && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));
}
