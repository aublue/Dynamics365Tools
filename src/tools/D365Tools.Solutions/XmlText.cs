// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>The text of an XML file without its byte order mark.</summary>
/// <param name="HasBom">Whether the file started with a UTF-8 byte order mark.</param>
/// <param name="Text">The text.</param>
internal sealed record XmlDocumentText(bool HasBom, string Text);

/// <summary>Strict UTF-8 reading and writing of XML files.</summary>
internal static class XmlText
{
    private const char ByteOrderMark = '﻿';

    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Decodes a file and checks that it is well-formed UTF-8 XML.</summary>
    /// <param name="bytes">The file content.</param>
    /// <param name="path">The path shown in errors.</param>
    /// <returns>The text.</returns>
    /// <exception cref="D365Exception">The file is not UTF-8 or not well-formed.</exception>
    public static XmlDocumentText Read(byte[] bytes, string path)
    {
        var text = Decode(bytes, path);
        var withoutBom = text.TrimStart(ByteOrderMark);
        Validate(withoutBom, path);
        return new XmlDocumentText(text.Length != withoutBom.Length, withoutBom);
    }

    /// <summary>Encodes text as UTF-8.</summary>
    /// <param name="text">The text.</param>
    /// <param name="withBom">Whether to start with a byte order mark.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Write(string text, bool withBom) => _utf8.GetBytes(withBom ? ByteOrderMark + text : text);

    private static string Decode(byte[] bytes, string path)
    {
        var utf16 = bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF));
        if (utf16)
        {
            throw Unsupported(path);
        }

        try
        {
            return _utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw Unsupported(path);
        }
    }

    private static void Validate(string text, string path)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var document = XDocument.Load(reader);
            if (!IsUtf8(document.Declaration?.Encoding))
            {
                throw Unsupported(path);
            }
        }
        catch (XmlException exception)
        {
            throw new D365Exception(
                SolutionErrorKeys.XmlInvalid,
                new TranslationArgument("path", path),
                new TranslationArgument("reason", exception.Message));
        }
    }

    private static bool IsUtf8(string? declared) => declared is null || declared.Equals("utf-8", StringComparison.OrdinalIgnoreCase);

    private static D365Exception Unsupported(string path) =>
        new(SolutionErrorKeys.EncodingUnsupported, new TranslationArgument("path", path));
}
