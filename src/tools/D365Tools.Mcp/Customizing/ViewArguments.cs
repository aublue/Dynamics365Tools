// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using D365Tools.Mcp.Tools;
using D365Tools.Solutions.Customizing;

namespace D365Tools.Mcp.Customizing;

/// <summary>
/// Reads the view content arguments: the structured sections (<c>columns</c>, <c>sort</c>, <c>filter</c>,
/// <c>links</c>) or the raw <c>fetchXml</c> and <c>layoutXml</c>, never both.
/// </summary>
internal static class ViewArguments
{
    /// <summary>The raw FetchXML argument.</summary>
    public const string FetchArgument = "fetchXml";

    /// <summary>The raw layout argument.</summary>
    public const string LayoutArgument = "layoutXml";

    private const string ColumnsArgument = "columns";
    private const string SortArgument = "sort";
    private const string FilterArgument = "filter";
    private const string LinksArgument = "links";
    private const int DefaultWidth = 150;

    /// <summary>Reads the structured sections.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The change; empty when no section is given.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">A section is malformed, or raw XML is given as well.</exception>
    public static ViewSpec Spec(ToolArguments arguments)
    {
        var spec = new ViewSpec
        {
            Columns = Section(arguments, ColumnsArgument, Column),
            Sort = Section(arguments, SortArgument, Sort),
            ReplacesFilter = arguments.Has(FilterArgument),
            Filter = arguments.Optional(FilterArgument) is { } filter ? RootFilter(filter) : null,
            Links = Section(arguments, LinksArgument, Link),
        };
        return spec.IsEmpty || !HasRaw(arguments) ? spec : throw new Runtime.Errors.D365Exception(McpErrorKeys.ViewSourceAmbiguous);
    }

    /// <summary>Returns whether raw XML is given.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns><see langword="true"/> when <c>fetchXml</c> or <c>layoutXml</c> is given.</returns>
    public static bool HasRaw(ToolArguments arguments) => arguments.Has(FetchArgument) || arguments.Has(LayoutArgument);

    /// <summary>The query after the change: the raw XML (missing parts taken from <paramref name="current"/>) or the structured change applied.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="current">The current query.</param>
    /// <param name="spec">The structured change.</param>
    /// <returns>The new query.</returns>
    public static ViewQuery Apply(ToolArguments arguments, ViewQuery current, ViewSpec spec) =>
        HasRaw(arguments)
            ? ViewQuery.Parse(arguments.OptionalString(FetchArgument) ?? current.FetchXml, arguments.OptionalString(LayoutArgument) ?? current.LayoutXml)
            : current.Apply(spec);

    private static List<T>? Section<T>(ToolArguments arguments, string name, System.Func<JsonElement, string, T> read)
    {
        if (arguments.Optional(name) is not { } value)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray().Select(item => read(item, name))] : throw ToolArguments.Invalid(name);
    }

    private static ViewColumn Column(JsonElement item, string argument)
    {
        if (item.ValueKind == JsonValueKind.String)
        {
            return new ViewColumn(NonBlank(item, argument), DefaultWidth);
        }

        var name = Text(item, "name", argument);
        return new ViewColumn(name, JsonProperties.Optional(item, "width") is { } value ? Positive(value, argument) : DefaultWidth);
    }

    private static ViewSort Sort(JsonElement item, string argument) =>
        new(Text(item, "column", argument), JsonProperties.Optional(item, "descending") is { } descending && Bool(descending, argument));

    private static ViewLink Link(JsonElement item, string argument) =>
        new(Text(item, "alias", argument), Text(item, "table", argument), Text(item, "from", argument), Text(item, "to", argument), LinkType(item, argument))
        {
            Filter = JsonProperties.Optional(item, FilterArgument) is { ValueKind: not JsonValueKind.Null } filter ? Filter(filter, argument) : null,
            Links = JsonProperties.Optional(item, LinksArgument) is { ValueKind: JsonValueKind.Array } links ? [.. links.EnumerateArray().Select(link => Link(link, argument))] : [],
        };

    private static string LinkType(JsonElement item, string argument) =>
        JsonProperties.Optional(item, "linkType") is { } type ? Choice(type, argument, "inner", "outer") : "outer";

    // An empty filter (no conditions, no nested filters) removes the filter.
    private static ViewFilter? RootFilter(JsonElement value)
    {
        var filter = Filter(value, FilterArgument);
        return filter.Conditions.Count == 0 && filter.Filters.Count == 0 ? null : filter;
    }

    private static ViewFilter Filter(JsonElement value, string argument)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw ToolArguments.Invalid(argument);
        }

        return new ViewFilter(
            JsonProperties.Optional(value, "type") is { } type ? Choice(type, argument, "and", "or") : "and",
            [.. Items(value, "conditions", argument).Select(item => Condition(item, argument))],
            [.. Items(value, "filters", argument).Select(item => Filter(item, argument))])
        {
            QuickFind = JsonProperties.Optional(value, "quickFind") is { } quickFind && Bool(quickFind, argument),
        };
    }

    private static ViewCondition Condition(JsonElement item, string argument)
    {
        List<string> values = JsonProperties.Optional(item, "value") is { } single
            ? [Value(single, argument)]
            : [.. Items(item, "values", argument).Select(value => Value(value, argument))];
        return new ViewCondition(Text(item, "column", argument), JsonProperties.Optional(item, "operator") is { } op ? NonBlank(op, argument) : "eq", values);
    }

    private static List<JsonElement> Items(JsonElement item, string name, string argument) =>
        JsonProperties.Optional(item, name) switch
        {
            null => [],
            { ValueKind: JsonValueKind.Array } array => [.. array.EnumerateArray()],
            _ => throw ToolArguments.Invalid(argument),
        };

    private static string Value(JsonElement value, string argument) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "1",
        JsonValueKind.False => "0",
        _ => throw ToolArguments.Invalid(argument),
    };

    private static string Text(JsonElement item, string name, string argument) =>
        item.ValueKind == JsonValueKind.Object && JsonProperties.Optional(item, name) is { } value ? NonBlank(value, argument) : throw ToolArguments.Invalid(argument);

    private static string NonBlank(JsonElement value, string argument) =>
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()!.Trim() : throw ToolArguments.Invalid(argument);

    private static string Choice(JsonElement value, string argument, params string[] allowed) =>
        value.ValueKind == JsonValueKind.String && allowed.Contains(value.GetString()) ? value.GetString()! : throw ToolArguments.Invalid(argument);

    private static int Positive(JsonElement value, string argument) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number > 0 ? number : throw ToolArguments.Invalid(argument);

    private static bool Bool(JsonElement value, string argument) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw ToolArguments.Invalid(argument),
    };
}
