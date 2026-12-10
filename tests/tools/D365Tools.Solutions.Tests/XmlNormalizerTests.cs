// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class XmlNormalizerTests
{
    private const string Bom = "﻿";

    private static string Run(string xml, bool bom = false) =>
        Encoding.UTF8.GetString(XmlNormalizer.Normalize(new UTF8Encoding(bom).GetBytes(xml), "x.xml"));

    private static string Body(string xml) => Run(xml).TrimStart('﻿');

    [TestMethod]
    public void Normalize_AddsBom_WhenMissing()
    {
        var bytes = XmlNormalizer.Normalize(Encoding.UTF8.GetBytes("<a/>"), "x.xml");

        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'<', (byte)'a', (byte)'/', (byte)'>' }, bytes);
    }

    [TestMethod]
    public void Normalize_KeepsOneBom_WhenPresentOrRepeated()
    {
        Assert.AreEqual(Bom + "<a/>", Run("<a/>", bom: true));
        Assert.AreEqual(Bom + "<a/>", Run(Bom + "<a/>", bom: true));
    }

    [TestMethod]
    public void Normalize_ConvertsCrLfAndCrToLf()
    {
        Assert.AreEqual("<a>\n  <b/>\n  <c/>\n</a>", Body("<a>\r\n  <b/>\r  <c/>\n</a>"));
    }

    [TestMethod]
    public void Normalize_RemovesWhitespaceAfterTheRoot_ButNotInside()
    {
        Assert.AreEqual("<a> x </a>", Body("<a> x </a>\n\n  \n"));
    }

    [TestMethod]
    public void Normalize_KeepsAMarkupTokenAtTheEnd()
    {
        Assert.AreEqual("<a/>\n<!-- end -->", Body("<a/>\n<!-- end -->\n"));
    }

    [TestMethod]
    public void Normalize_KeepsFormOfEmptyElements_AndEscapes()
    {
        const string Xml = "<a xmlns:xsi=\"u\"><b xsi:nil=\"true\"></b><c /><d/><e>&amp;&lt;&#10;</e></a>";

        Assert.AreEqual(Xml, Body(Xml));
    }

    [TestMethod]
    public void Normalize_SortsAttributes_KeepsNamespacesFirst()
    {
        Assert.AreEqual(
            "<r xmlns:xsi=\"u\" a=\"1\" version=\"2\"><x B=\"1\" a=\"2\"/></r>",
            Body("<r version=\"2\" xmlns:xsi=\"u\" a=\"1\"><x a=\"2\" B=\"1\"/></r>"));
    }

    [TestMethod]
    public void Normalize_DoesNotSortAttributesInTextCommentsOrCdata()
    {
        const string Xml = "<r><!-- <a z=\"1\" a=\"2\"> --><![CDATA[<a z=\"1\" a=\"2\"/>]]>&lt;a z=\"1\" a=\"2\"/&gt;</r>";

        Assert.AreEqual(Xml, Body(Xml));
    }

    [TestMethod]
    public void Normalize_SortsRootComponents_ByTypeThenName()
    {
        const string Input = "<m>\n  <RootComponents>\n    <RootComponent type=\"61\" schemaName=\"b.js\" behavior=\"0\" />\n    <RootComponent type=\"9\" schemaName=\"z\" />\n    <RootComponent type=\"61\" schemaName=\"a.js\" />\n    <RootComponent type=\"1\" schemaName=\"account\" />\n  </RootComponents>\n</m>";

        var output = Body(Input);

        Assert.AreEqual(
            "<m>\n  <RootComponents>\n    <RootComponent schemaName=\"account\" type=\"1\" />\n    <RootComponent schemaName=\"z\" type=\"9\" />\n    <RootComponent schemaName=\"a.js\" type=\"61\" />\n    <RootComponent behavior=\"0\" schemaName=\"b.js\" type=\"61\" />\n  </RootComponents>\n</m>",
            output);
    }

    [TestMethod]
    public void Normalize_RootComponents_UsesIdWhenThereIsNoSchemaName()
    {
        var output = Body("<RootComponents><RootComponent type=\"2\" id=\"{b}\" behavior=\"1\"/><RootComponent type=\"2\" id=\"{a}\" behavior=\"2\"/></RootComponents>");

        Assert.AreEqual("<RootComponents><RootComponent behavior=\"2\" id=\"{a}\" type=\"2\"/><RootComponent behavior=\"1\" id=\"{b}\" type=\"2\"/></RootComponents>", output);
    }

    [TestMethod]
    public void Normalize_RootComponents_SchemaNameWinsOverId()
    {
        var output = Body("<RootComponents><RootComponent type=\"2\" id=\"{a}\" schemaName=\"z\" behavior=\"1\"/><RootComponent type=\"2\" id=\"{z}\" schemaName=\"a\" behavior=\"2\"/></RootComponents>");

        Assert.AreEqual("<RootComponents><RootComponent behavior=\"2\" id=\"{z}\" schemaName=\"a\" type=\"2\"/><RootComponent behavior=\"1\" id=\"{a}\" schemaName=\"z\" type=\"2\"/></RootComponents>", output);
    }

    [TestMethod]
    public void Normalize_RootComponents_UnknownTypeAndMissingNameSortLast()
    {
        var output = Body("<RootComponents><RootComponent type=\"x\" schemaName=\"a\"/><RootComponent schemaName=\"b\"/><RootComponent type=\"99\" schemaName=\"c\"/><RootComponent type=\"99\"/><RootComponent type=\"99\" schemaName=\"A\"/></RootComponents>");

        Assert.AreEqual(
            "<RootComponents><RootComponent type=\"99\"/><RootComponent schemaName=\"A\" type=\"99\"/><RootComponent schemaName=\"c\" type=\"99\"/><RootComponent schemaName=\"a\" type=\"x\"/><RootComponent schemaName=\"b\"/></RootComponents>",
            output);
    }

    [TestMethod]
    public void Normalize_RootComponents_IdenticalKeysFallBackToTagText()
    {
        var output = Body("<RootComponents><RootComponent type=\"1\" schemaName=\"a\" behavior=\"2\"/><RootComponent type=\"1\" schemaName=\"a\" behavior=\"1\"/></RootComponents>");

        Assert.AreEqual("<RootComponents><RootComponent behavior=\"1\" schemaName=\"a\" type=\"1\"/><RootComponent behavior=\"2\" schemaName=\"a\" type=\"1\"/></RootComponents>", output);
    }

    [TestMethod]
    public void Normalize_RootComponents_NumbersSortNumericallyNotAsText()
    {
        var output = Body("<RootComponents><RootComponent type=\"10\" schemaName=\"a\"/><RootComponent type=\"9\" schemaName=\"a\"/></RootComponents>");

        Assert.IsTrue(output.IndexOf("type=\"9\"", StringComparison.Ordinal) < output.IndexOf("type=\"10\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Normalize_RootComponents_WithCommentInside_IsNotReordered()
    {
        const string Xml = "<RootComponents><RootComponent schemaName=\"b\" type=\"2\"/><!-- keep --><RootComponent schemaName=\"a\" type=\"1\"/></RootComponents>";

        Assert.AreEqual(Xml, Body(Xml));
    }

    [TestMethod]
    public void Normalize_RootComponents_WithChildElementsOrOtherElements_IsNotReordered()
    {
        const string Nested = "<RootComponents><RootComponent schemaName=\"b\" type=\"2\"><Sub/></RootComponent><RootComponent schemaName=\"a\" type=\"1\"/></RootComponents>";
        const string Other = "<RootComponents><RootComponent schemaName=\"b\" type=\"2\"/><Other/><RootComponent schemaName=\"a\" type=\"1\"/></RootComponents>";

        Assert.AreEqual(Nested, Body(Nested));
        Assert.AreEqual(Other, Body(Other));
    }

    [TestMethod]
    public void Normalize_RootComponents_WithTextInside_IsNotReordered()
    {
        const string Xml = "<RootComponents>x<RootComponent schemaName=\"b\" type=\"2\"/><RootComponent schemaName=\"a\" type=\"1\"/></RootComponents>";

        Assert.AreEqual(Xml, Body(Xml));
    }

    [TestMethod]
    public void Normalize_RootComponents_EmptyOrSelfClosed_IsFine()
    {
        Assert.AreEqual("<RootComponents></RootComponents>", Body("<RootComponents></RootComponents>"));
        Assert.AreEqual("<RootComponents />", Body("<RootComponents />"));
    }

    [TestMethod]
    public void Normalize_TwoRootComponentsBlocks_AreSortedIndependently()
    {
        var output = Body("<r><RootComponents><RootComponent type=\"2\"/><RootComponent type=\"1\"/></RootComponents><RootComponents><RootComponent type=\"4\"/><RootComponent type=\"3\"/></RootComponents></r>");

        Assert.AreEqual("<r><RootComponents><RootComponent type=\"1\"/><RootComponent type=\"2\"/></RootComponents><RootComponents><RootComponent type=\"3\"/><RootComponent type=\"4\"/></RootComponents></r>", output);
    }

    [TestMethod]
    public void Normalize_OtherElementOrder_IsNeverChanged()
    {
        const string Xml = "<forms><cell id=\"2\"/><cell id=\"1\"/><row><cell id=\"b\"/><cell id=\"a\"/></row></forms>";

        Assert.AreEqual(Xml, Body(Xml));
    }

    [TestMethod]
    public void Normalize_IsIdempotent()
    {
        const string Xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<r z=\"1\" xmlns:a=\"u\" a=\"2\">\r\n<RootComponents><RootComponent type=\"2\" a=\"1\"/><RootComponent type=\"1\"/></RootComponents>\r\n<e></e></r>\r\n";

        var once = XmlNormalizer.Normalize(Encoding.UTF8.GetBytes(Xml), "x.xml");
        var twice = XmlNormalizer.Normalize(once, "x.xml");

        CollectionAssert.AreEqual(once, twice);
    }

    [TestMethod]
    public void Normalize_Utf8Characters_SurviveTheRoundTrip()
    {
        Assert.AreEqual("<a b=\"äöü €\">日本語</a>", Body("<a b=\"äöü €\">日本語</a>"));
    }

    [TestMethod]
    public void Normalize_Utf8Declaration_IsAccepted()
    {
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", Body("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>"));
        Assert.AreEqual("<?xml version=\"1.0\"?><a/>", Body("<?xml version=\"1.0\"?><a/>"));
    }

    [TestMethod]
    public void Normalize_OtherEncodingDeclaration_IsRejected()
    {
        var error = Expect.Error(() => Run("<?xml version=\"1.0\" encoding=\"utf-16\"?><a/>"), "solution.xml.encodingUnsupported");
        Assert.AreEqual("x.xml", Expect.Argument(error, "path"));
    }

    [TestMethod]
    public void Normalize_Utf16Bom_IsRejected()
    {
        Expect.Error(() => XmlNormalizer.Normalize([0xFF, 0xFE, 0x3C, 0x00], "x.xml"), "solution.xml.encodingUnsupported");
        Expect.Error(() => XmlNormalizer.Normalize([0xFE, 0xFF, 0x00, 0x3C], "x.xml"), "solution.xml.encodingUnsupported");
    }

    [TestMethod]
    public void Normalize_OneBytePrefixThatIsNotAUtf16Bom_IsNotRejectedAsUtf16()
    {
        Expect.Error(() => XmlNormalizer.Normalize([0xFF], "x.xml"), "solution.xml.encodingUnsupported");
        Expect.Error(() => XmlNormalizer.Normalize([0xFE, 0x41], "x.xml"), "solution.xml.encodingUnsupported");
        Expect.Error(() => XmlNormalizer.Normalize([0x41, 0xFE], "x.xml"), "solution.xml.encodingUnsupported");
    }

    [TestMethod]
    public void Normalize_InvalidUtf8_IsRejected()
    {
        Expect.Error(() => XmlNormalizer.Normalize([(byte)'<', (byte)'a', (byte)'>', 0xC3, (byte)'<', (byte)'/', (byte)'a', (byte)'>'], "x.xml"), "solution.xml.encodingUnsupported");
    }

    [TestMethod]
    public void Normalize_MalformedXml_ReportsPathAndReason()
    {
        var error = Expect.Error(() => XmlNormalizer.Normalize(Encoding.UTF8.GetBytes("<a><b></a>"), "Other/x.xml"), "solution.xml.invalid");

        Assert.AreEqual("Other/x.xml", Expect.Argument(error, "path"));
        Assert.IsFalse(string.IsNullOrEmpty(Expect.Argument(error, "reason")));
    }

    [TestMethod]
    public void Normalize_DocumentTypeDeclaration_IsRejected()
    {
        Expect.Error(() => Run("<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>"), "solution.xml.invalid");
    }
}
