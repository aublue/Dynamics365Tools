// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;

namespace D365Tools.Solutions;

/// <summary>The kind of a piece of XML text.</summary>
internal enum XmlTokenKind
{
    /// <summary>Character data between tags.</summary>
    Text,

    /// <summary>A start tag.</summary>
    StartTag,

    /// <summary>An end tag.</summary>
    EndTag,

    /// <summary>An empty-element tag.</summary>
    EmptyTag,

    /// <summary>A comment, CDATA section, processing instruction or declaration.</summary>
    Markup,
}

/// <summary>One piece of the original text; concatenating all pieces gives the input back.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Text">The exact original text.</param>
internal readonly record struct XmlToken(XmlTokenKind Kind, string Text);

/// <summary>
/// Splits well-formed XML into tokens without changing a single character. This is not a parser: callers
/// validate the document first. Working on text keeps the form of empty elements and all whitespace.
/// </summary>
internal static class XmlScanner
{
    /// <summary>Splits the text.</summary>
    /// <param name="xml">Well-formed XML.</param>
    /// <returns>The tokens in document order.</returns>
    public static List<XmlToken> Scan(string xml)
    {
        var tokens = new List<XmlToken>();
        var position = 0;
        while (position < xml.Length)
        {
            var end = xml[position] == '<' ? EndOfMarkup(xml, position) : EndOfText(xml, position);
            tokens.Add(new XmlToken(Classify(xml, position, end), xml[position..end]));
            position = end;
        }

        return tokens;
    }

    private static int EndOfText(string xml, int start)
    {
        var next = xml.IndexOf('<', start);
        return next == -1 ? xml.Length : next;
    }

    private static int EndOfMarkup(string xml, int start)
    {
        if (At(xml, start, "<!--"))
        {
            return After(xml, start, "-->");
        }

        if (At(xml, start, "<![CDATA["))
        {
            return After(xml, start, "]]>");
        }

        return At(xml, start, "<?") ? After(xml, start, "?>") : EndOfTag(xml, start);
    }

    private static bool At(string xml, int index, string prefix) =>
        string.CompareOrdinal(xml, index, prefix, 0, prefix.Length) == 0;

    private static int After(string xml, int start, string terminator) =>
        xml.IndexOf(terminator, start, StringComparison.Ordinal) + terminator.Length;

    private static int EndOfTag(string xml, int start)
    {
        var quote = '\0';
        var index = start + 1;
        while (quote != '\0' || xml[index] != '>')
        {
            quote = NextQuote(quote, xml[index]);
            index++;
        }

        return index + 1;
    }

    private static char NextQuote(char quote, char current)
    {
        if (quote == '\0')
        {
            return current is '"' or '\'' ? current : '\0';
        }

        return current == quote ? '\0' : quote;
    }

    private static XmlTokenKind Classify(string xml, int start, int end)
    {
        if (xml[start] != '<')
        {
            return XmlTokenKind.Text;
        }

        if (xml[start + 1] is '!' or '?')
        {
            return XmlTokenKind.Markup;
        }

        if (xml[start + 1] == '/')
        {
            return XmlTokenKind.EndTag;
        }

        return xml[end - 2] == '/' ? XmlTokenKind.EmptyTag : XmlTokenKind.StartTag;
    }
}
