// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Queries;

/// <summary>
/// Translates the compact JSON query (<c>table</c>, <c>columns</c>, <c>filter</c>, <c>filterType</c>,
/// <c>orderBy</c>, <c>top</c>) into FetchXML, so that both query forms share one checked execution path. Values
/// are written as FetchXML text; Dataverse converts them to the column type.
/// </summary>
internal static class CompactQuery
{
    private static readonly Dictionary<string, string> Operators = new(StringComparer.Ordinal)
    {
        ["eq"] = "eq",
        ["ne"] = "ne",
        ["gt"] = "gt",
        ["ge"] = "ge",
        ["lt"] = "lt",
        ["le"] = "le",
        ["like"] = "like",
        ["notLike"] = "not-like",
        ["in"] = "in",
        ["notIn"] = "not-in",
        ["null"] = "null",
        ["notNull"] = "not-null",
    };

    private static readonly HashSet<string> ListOperators = new(StringComparer.Ordinal) { "in", "not-in" };
    private static readonly HashSet<string> UnaryOperators = new(StringComparer.Ordinal) { "null", "not-null" };

    /// <summary>Gets the operator names accepted in <c>filter[].operator</c>.</summary>
    public static IEnumerable<string> OperatorNames => Operators.Keys;

    /// <summary>Builds the FetchXML.</summary>
    /// <param name="arguments">The tool arguments.</param>
    /// <returns>The FetchXML text.</returns>
    /// <exception cref="D365Exception">An argument is missing or invalid.</exception>
    public static string ToFetchXml(ToolArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var entity = new XElement("entity", new XAttribute("name", arguments.RequiredString("table")));
        entity.Add(arguments.RequiredStrings("columns").Select(column => new XElement("attribute", new XAttribute("name", column))));
        entity.Add(arguments.OptionalObjects("orderBy").Select(Order));
        var conditions = arguments.OptionalObjects("filter").Select(Condition).ToList();
        if (conditions.Count > 0)
        {
            entity.Add(new XElement("filter", new XAttribute("type", FilterType(arguments)), conditions));
        }

        var fetch = new XElement("fetch", entity);
        if (arguments.OptionalPositiveInt("top") is { } top)
        {
            fetch.SetAttributeValue("count", top);
        }

        return fetch.ToString(SaveOptions.DisableFormatting);
    }

    private static string FilterType(ToolArguments arguments) => arguments.OptionalString("filterType") switch
    {
        null or "and" => "and",
        "or" => "or",
        _ => throw ToolArguments.Invalid("filterType"),
    };

    private static XElement Order(JsonElement item)
    {
        var order = Inner(item);
        var element = new XElement("order", new XAttribute("attribute", order.RequiredString("column")));
        if (order.Flag("descending"))
        {
            element.SetAttributeValue("descending", "true");
        }

        return element;
    }

    private static XElement Condition(JsonElement item)
    {
        var condition = Inner(item);
        var name = condition.OptionalString("operator") ?? "eq";
        var fetchOperator = Operators.TryGetValue(name, out var mapped)
            ? mapped
            : throw new D365Exception(McpErrorKeys.OperatorUnknown, new TranslationArgument("operator", name));
        var element = new XElement(
            "condition",
            new XAttribute("attribute", condition.RequiredString("column")),
            new XAttribute("operator", fetchOperator));
        AddValues(element, fetchOperator, item);
        return element;
    }

    private static void AddValues(XElement condition, string fetchOperator, JsonElement item)
    {
        if (UnaryOperators.Contains(fetchOperator))
        {
            return;
        }

        var value = item.TryGetProperty("value", out var found) ? found : throw ToolArguments.Missing("filter.value");
        if (ListOperators.Contains(fetchOperator))
        {
            condition.Add(ListOf(value).Select(entry => new XElement("value", Text(entry))));
            return;
        }

        condition.SetAttributeValue("value", Text(value));
    }

    private static List<JsonElement> ListOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            ? [.. value.EnumerateArray()]
            : throw ToolArguments.Invalid("filter.value");

    private static string Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "1",
        JsonValueKind.False => "0",
        _ => throw ToolArguments.Invalid("filter.value"),
    };

    private static ToolArguments Inner(JsonElement item) =>
        new(item.EnumerateObject().Select(property => KeyValuePair.Create(property.Name, property.Value)));
}
