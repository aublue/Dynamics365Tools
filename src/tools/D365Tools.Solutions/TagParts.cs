// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Solutions;

/// <summary>One attribute of a tag, kept as its exact original text.</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="Text">The original text, <c>name="value"</c>.</param>
internal sealed record TagAttribute(string Name, string Text)
{
    /// <summary>Gets a value indicating whether this is a namespace declaration.</summary>
    public bool IsNamespace => Name == "xmlns" || Name.StartsWith("xmlns:", StringComparison.Ordinal);

    /// <summary>Gets the raw value between the quotes.</summary>
    public string Value
    {
        get
        {
            var quoted = Text[(Text.IndexOf('=', StringComparison.Ordinal) + 1)..].Trim();
            return quoted[1..^1];
        }
    }
}

/// <summary>A start or empty-element tag split into name, attributes and the closing part.</summary>
internal sealed class TagParts
{
    private TagParts(string name, IReadOnlyList<TagAttribute> attributes, string suffix)
    {
        Name = name;
        Attributes = attributes;
        Suffix = suffix;
    }

    /// <summary>Gets the element name.</summary>
    public string Name { get; }

    /// <summary>Gets the attributes in original order.</summary>
    public IReadOnlyList<TagAttribute> Attributes { get; }

    /// <summary>Gets the original text after the last attribute, for example <c> /&gt;</c>.</summary>
    public string Suffix { get; }

    /// <summary>Splits a start or empty-element tag.</summary>
    /// <param name="tag">The tag text.</param>
    /// <returns>The parts.</returns>
    public static TagParts Parse(string tag)
    {
        var position = 1;
        while (!IsNameEnd(tag[position]))
        {
            position++;
        }

        var name = tag[1..position];
        var attributes = new List<TagAttribute>();
        while (true)
        {
            var start = SkipWhitespace(tag, position);
            if (tag[start] is '/' or '>')
            {
                return new TagParts(name, attributes, tag[position..]);
            }

            position = EndOfAttribute(tag, start);
            var text = tag[start..position];
            attributes.Add(new TagAttribute(text[..text.IndexOfAny(['=', ' ', '\t', '\n'])], text));
        }
    }

    /// <summary>Gets the value of an attribute.</summary>
    /// <param name="name">The attribute name.</param>
    /// <returns>The raw value, or <see langword="null"/>.</returns>
    public string? ValueOf(string name) => Attributes.FirstOrDefault(attribute => attribute.Name == name)?.Value;

    /// <summary>
    /// Returns the tag with namespace declarations first (original order) and all other attributes sorted by
    /// name (ordinal). A tag that is already in this order is returned unchanged, including its whitespace.
    /// </summary>
    /// <param name="original">The original tag text.</param>
    /// <returns>The tag text.</returns>
    public string Sorted(string original)
    {
        var ordered = Attributes
            .OrderBy(attribute => attribute.IsNamespace ? 0 : 1)
            .ThenBy(attribute => attribute.IsNamespace ? string.Empty : attribute.Name, StringComparer.Ordinal)
            .ToList();
        return ordered.SequenceEqual(Attributes)
            ? original
            : "<" + Name + string.Concat(ordered.Select(attribute => " " + attribute.Text)) + Suffix;
    }

    private static bool IsNameEnd(char value) => char.IsWhiteSpace(value) || value is '/' or '>';

    private static int SkipWhitespace(string tag, int position)
    {
        while (char.IsWhiteSpace(tag[position]))
        {
            position++;
        }

        return position;
    }

    private static int EndOfAttribute(string tag, int start)
    {
        var quote = tag.IndexOfAny(['"', '\''], start);
        return tag.IndexOf(tag[quote], quote + 1) + 1;
    }
}
