// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using D365Tools.ConfigData.Files;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.ConfigData.Schema;

/// <summary>
/// Reads the <c>filter</c> of a schema table: FetchXML, either a whole <c>fetch</c> or only its <c>filter</c>. The first
/// filter must be an and-filter of conditions on fields of the table.
/// </summary>
internal static class FetchFilter
{
    private static readonly Dictionary<string, ConditionOperator> Operators = new(StringComparer.Ordinal)
    {
        ["eq"] = ConditionOperator.Equal,
        ["ne"] = ConditionOperator.NotEqual,
        ["neq"] = ConditionOperator.NotEqual,
        ["null"] = ConditionOperator.Null,
        ["not-null"] = ConditionOperator.NotNull,
        ["in"] = ConditionOperator.In,
        ["like"] = ConditionOperator.Like,
        ["gt"] = ConditionOperator.GreaterThan,
        ["ge"] = ConditionOperator.GreaterEqual,
        ["lt"] = ConditionOperator.LessThan,
        ["le"] = ConditionOperator.LessEqual,
    };

    /// <summary>Parses the filter text.</summary>
    /// <param name="table">The table, for errors.</param>
    /// <param name="text">The FetchXML text; blank for no filter.</param>
    /// <param name="column">Finds a field of the table by name.</param>
    /// <returns>The conditions.</returns>
    /// <exception cref="D365Exception">The filter cannot be used (<see cref="ConfigDataErrorKeys.FilterInvalid"/>).</exception>
    public static IReadOnlyList<SchemaCondition> Parse(string table, string text, Func<string, SchemaColumn?> column)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var filter = Filter(table, text);
        if (SafeXml.Attribute(filter, "type") is not (null or "and") || filter.Elements().Any(element => element.Name.LocalName != "condition"))
        {
            throw Invalid(table, filter);
        }

        return filter.Elements().Select(condition => Condition(table, condition, column)).ToList();
    }

    private static D365Exception Invalid(string table, string detail) =>
        new(ConfigDataErrorKeys.FilterInvalid, new TranslationArgument("table", table), new TranslationArgument("detail", detail));

    private static D365Exception Invalid(string table, XElement element) => Invalid(table, element.ToString(SaveOptions.DisableFormatting));

    private static XElement Filter(string table, string text)
    {
        try
        {
            var root = SafeXml.Parse(text).Root!;
            return root.Name.LocalName == "filter" ? root : root.Descendants("filter").FirstOrDefault() ?? throw Invalid(table, root);
        }
        catch (XmlException exception)
        {
            throw Invalid(table, exception.Message);
        }
    }

    private static SchemaCondition Condition(string table, XElement element, Func<string, SchemaColumn?> find)
    {
        if (SafeXml.Attribute(element, "attribute") is not { } name
            || find(name) is not { } column
            || SafeXml.Attribute(element, "operator") is not { } text
            || !Operators.TryGetValue(text, out var condition))
        {
            throw Invalid(table, element);
        }

        var values = Values(column, condition, Texts(element)) ?? throw Invalid(table, element);
        return new SchemaCondition(column.Name, condition, values);
    }

    private static List<string> Texts(XElement element) =>
        SafeXml.Attribute(element, "value") is { } single ? [single] : element.Elements("value").Select(value => value.Value).ToList();

    private static bool Fits(SchemaColumn column, ConditionOperator condition, int count) =>
        column.Type != CmtType.OptionSetValueCollection
        && count == condition switch
        {
            ConditionOperator.Null or ConditionOperator.NotNull => 0,
            ConditionOperator.In => Math.Max(count, 1),
            _ => 1,
        };

    private static List<object>? Values(SchemaColumn column, ConditionOperator condition, List<string> texts)
    {
        if (!Fits(column, condition, texts.Count))
        {
            return null;
        }

        var values = new List<object>();
        foreach (var text in texts)
        {
            if (!ValueCodec.TryDecode(column, text, out var value))
            {
                return null;
            }

            values.Add(value switch
            {
                OptionSetValue option => option.Value,
                Money money => money.Value,
                _ => value!,
            });
        }

        return values;
    }
}
