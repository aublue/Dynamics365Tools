// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace D365Tools.Solutions;

/// <summary>
/// Normalizes the text of one unpacked solution XML file. Rules (see ADR 38): UTF-8 with byte order mark,
/// LF line endings, no whitespace after the last markup, attributes sorted inside each tag, and the
/// <c>RootComponent</c> entries of the solution manifest sorted. Nothing else is touched: no value is
/// rewritten, no element is reordered, no empty element changes its form.
/// </summary>
public static class XmlNormalizer
{
    private const string RootComponents = "RootComponents";
    private const string RootComponent = "RootComponent";

    /// <summary>Normalizes the content of a file.</summary>
    /// <param name="bytes">The file content.</param>
    /// <param name="path">The path shown in errors.</param>
    /// <returns>The normalized content.</returns>
    /// <exception cref="D365Tools.Runtime.Errors.D365Exception">The file is not UTF-8 or not well-formed XML.</exception>
    public static byte[] Normalize(byte[] bytes, string path)
    {
        var document = XmlText.Read(bytes, path);
        var text = document.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var tokens = XmlScanner.Scan(text).Select(SortAttributes).ToList();
        SortRootComponents(tokens);
        TrimEnd(tokens);
        return XmlText.Write(string.Concat(tokens.Select(token => token.Text)), withBom: true);
    }

    private static XmlToken SortAttributes(XmlToken token) =>
        token.Kind is XmlTokenKind.StartTag or XmlTokenKind.EmptyTag
            ? token with { Text = TagParts.Parse(token.Text).Sorted(token.Text) }
            : token;

    private static void TrimEnd(List<XmlToken> tokens)
    {
        if (tokens[^1].Kind == XmlTokenKind.Text)
        {
            tokens.RemoveAt(tokens.Count - 1);
        }
    }

    private static void SortRootComponents(List<XmlToken> tokens)
    {
        for (var start = 0; start < tokens.Count; start++)
        {
            if (IsStartOf(tokens[start], RootComponents))
            {
                var end = tokens.FindIndex(start, token => token.Kind == XmlTokenKind.EndTag && token.Text.StartsWith("</" + RootComponents, StringComparison.Ordinal));
                SortBlock(tokens, start + 1, end);
            }
        }
    }

    private static bool IsStartOf(XmlToken token, string name) =>
        token.Kind == XmlTokenKind.StartTag && TagParts.Parse(token.Text).Name == name;

    private static void SortBlock(List<XmlToken> tokens, int first, int end)
    {
        var slots = Enumerable.Range(first, end - first).Where(index => tokens[index].Kind != XmlTokenKind.Text).ToList();
        var sortable = slots.All(index => IsEmptyOf(tokens[index], RootComponent))
            && Enumerable.Range(first, end - first).Except(slots).All(index => string.IsNullOrWhiteSpace(tokens[index].Text));
        if (!sortable)
        {
            return;
        }

        var sorted = slots.Select(index => tokens[index]).OrderBy(TypeOf)
            .ThenBy(NameOf, StringComparer.Ordinal)
            .ThenBy(token => token.Text, StringComparer.Ordinal)
            .ToList();
        for (var i = 0; i < slots.Count; i++)
        {
            tokens[slots[i]] = sorted[i];
        }
    }

    private static bool IsEmptyOf(XmlToken token, string name) =>
        token.Kind == XmlTokenKind.EmptyTag && TagParts.Parse(token.Text).Name == name;

    private static long TypeOf(XmlToken token) =>
        long.TryParse(TagParts.Parse(token.Text).ValueOf("type"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : long.MaxValue;

    private static string NameOf(XmlToken token)
    {
        var tag = TagParts.Parse(token.Text);
        return tag.ValueOf("schemaName") ?? tag.ValueOf("id") ?? string.Empty;
    }
}
