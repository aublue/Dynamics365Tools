// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>Evaluates filters and conditions. Comparisons with a missing (null) column are false, as in SQL.</summary>
internal static class FilterEvaluator
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    private static readonly Dictionary<ConditionOperator, Func<object, object[], bool>> Comparisons = new()
    {
        [ConditionOperator.Equal] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) == 0,
        [ConditionOperator.NotEqual] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) != 0,
        [ConditionOperator.GreaterThan] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) > 0,
        [ConditionOperator.GreaterEqual] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) >= 0,
        [ConditionOperator.LessThan] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) < 0,
        [ConditionOperator.LessEqual] = (value, arguments) => ValueComparer.Compare(value, arguments[0]) <= 0,
        [ConditionOperator.In] = (value, arguments) => arguments.Any(argument => ValueComparer.Compare(value, argument) == 0),
        [ConditionOperator.Between] = (value, arguments) =>
            ValueComparer.Compare(value, arguments[0]) >= 0 && ValueComparer.Compare(value, arguments[1]) <= 0,
        [ConditionOperator.Like] = (value, arguments) => IsLike(value, arguments[0]),
    };

    /// <summary>The operators the in-memory query engine understands.</summary>
    public static IEnumerable<ConditionOperator> SupportedOperators =>
        Comparisons.Keys.Concat([ConditionOperator.Null, ConditionOperator.NotNull]);

    public static bool Matches(FilterExpression filter, QueryRow row)
    {
        var results = filter.Conditions.Select(condition => Matches(condition, row))
            .Concat(filter.Filters.Select(child => Matches(child, row)))
            .ToList();

        // An empty filter does not restrict the rows, whatever its operator.
        return results.Count == 0 || (filter.FilterOperator == LogicalOperator.Or ? results.Contains(true) : !results.Contains(false));
    }

    private static bool Matches(ConditionExpression condition, QueryRow row)
    {
        var value = ValueComparer.Normalize(row.Resolve(condition.EntityName)?.GetAttributeValue<object>(condition.AttributeName));
        if (condition.Operator is ConditionOperator.Null or ConditionOperator.NotNull)
        {
            return (value is null) == (condition.Operator == ConditionOperator.Null);
        }

        return value is not null && Comparisons[condition.Operator](value, Arguments(condition));
    }

    private static object[] Arguments(ConditionExpression condition)
    {
        return condition.Values.SelectMany(Flatten).Select(ValueComparer.Normalize).Select(argument => argument!).ToArray();
    }

    private static IEnumerable<object> Flatten(object value)
    {
        return value is IEnumerable items and not string and not byte[] ? items.Cast<object>() : [value];
    }

    private static bool IsLike(object value, object pattern)
    {
        var expression = "^" + Regex.Escape(Convert.ToString(pattern, System.Globalization.CultureInfo.InvariantCulture)!)
            .Replace("%", ".*")
            .Replace("_", ".") + "$";
        return Regex.IsMatch(
            Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!,
            expression,
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
            RegexTimeout);
    }
}
