// SPDX-License-Identifier: MIT

#if NETFRAMEWORK
namespace System.Runtime.CompilerServices;

/// <summary>Polyfill for <c>CallerArgumentExpression</c> on target frameworks that lack the type.</summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
internal sealed class CallerArgumentExpressionAttribute : Attribute
{
    public CallerArgumentExpressionAttribute(string parameterName)
    {
        ParameterName = parameterName;
    }

    public string ParameterName { get; }
}
#endif
