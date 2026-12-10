// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace D365Tools.ConfigData.Files;

/// <summary>Reads XML without DTDs or external resources.</summary>
internal static class SafeXml
{
    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>Parses XML text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The document.</returns>
    /// <exception cref="XmlException">The text is not well-formed or contains a DTD.</exception>
    public static XDocument Parse(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), Settings);
        return XDocument.Load(reader);
    }

    /// <summary>Reads an attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public static string? Attribute(XElement element, string name) => element.Attribute(name)?.Value;

    /// <summary>Reads a yes/no attribute (<c>true</c> in any case means yes).</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute name.</param>
    /// <returns>Whether the attribute says yes.</returns>
    public static bool Flag(XElement element, string name) => string.Equals(Attribute(element, name), "true", StringComparison.OrdinalIgnoreCase);
}
