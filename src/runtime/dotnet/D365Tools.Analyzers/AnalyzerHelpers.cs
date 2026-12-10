// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace D365Tools.Analyzers;

/// <summary>Metadata names of the Dataverse SDK types the analyzers look for.</summary>
internal static class XrmTypeNames
{
    public const string Entity = "Microsoft.Xrm.Sdk.Entity";
    public const string AttributeCollection = "Microsoft.Xrm.Sdk.AttributeCollection";
    public const string ParameterCollection = "Microsoft.Xrm.Sdk.ParameterCollection";
    public const string EntityImageCollection = "Microsoft.Xrm.Sdk.EntityImageCollection";
    public const string Plugin = "Microsoft.Xrm.Sdk.IPlugin";
    public const string OrganizationService = "Microsoft.Xrm.Sdk.IOrganizationService";
    public const string ColumnSet = "Microsoft.Xrm.Sdk.Query.ColumnSet";
}

/// <summary>Small checks shared by the analyzers.</summary>
internal static class AnalyzerHelpers
{
    /// <summary>True when the first argument is a string literal (constants and variables are allowed).</summary>
    public static bool HasLiteralKey(ImmutableArray<IArgumentOperation> arguments) =>
        arguments.Length > 0 && arguments[0].Value is ILiteralOperation { ConstantValue: { HasValue: true, Value: string } };

    /// <summary>True when the operation is the constant <c>true</c>.</summary>
    public static bool IsTrue(IOperation? operation) =>
        operation is { ConstantValue: { HasValue: true, Value: true } };

    /// <summary>True when <paramref name="type"/> is <paramref name="target"/> or derives from it.</summary>
    public static bool IsOrDerivesFrom(ITypeSymbol? type, INamedTypeSymbol? target)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="type"/> is, or implements, the interface <paramref name="target"/>.</summary>
    public static bool Implements(ITypeSymbol? type, INamedTypeSymbol? target) =>
        type != null
        && (SymbolEqualityComparer.Default.Equals(type, target)
            || type.AllInterfaces.Any(candidate => SymbolEqualityComparer.Default.Equals(candidate, target)));

    /// <summary>True when the two symbols are the same.</summary>
    public static bool Same(ISymbol? left, ISymbol? right) => SymbolEqualityComparer.Default.Equals(left, right);
}
