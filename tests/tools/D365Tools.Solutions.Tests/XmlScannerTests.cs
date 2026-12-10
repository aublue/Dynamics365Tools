// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class XmlScannerTests
{
    [TestMethod]
    public void Scan_SplitsTagsAndText_AndKeepsEveryCharacter()
    {
        const string Xml = "<?xml version=\"1.0\"?>\n<a x=\"1\"><b/><c />text</c></a>\n";

        var tokens = XmlScanner.Scan(Xml);

        Assert.AreEqual(Xml, string.Concat(tokens.Select(token => token.Text)));
    }

    [TestMethod]
    public void Scan_ClassifiesKinds()
    {
        var kinds = XmlScanner.Scan("<?pi?><!-- c --><![CDATA[x]]><a><b/></a>t").Select(token => token.Kind).ToArray();

        CollectionAssert.AreEqual(
            new[]
            {
                XmlTokenKind.Markup,
                XmlTokenKind.Markup,
                XmlTokenKind.Markup,
                XmlTokenKind.StartTag,
                XmlTokenKind.EmptyTag,
                XmlTokenKind.EndTag,
                XmlTokenKind.Text,
            },
            kinds);
    }

    [TestMethod]
    public void Scan_CommentWithMarkupInside_IsOneToken()
    {
        var tokens = XmlScanner.Scan("<r><!-- <a> > --></r>");

        Assert.AreEqual(3, tokens.Count);
        Assert.AreEqual("<!-- <a> > -->", tokens[1].Text);
    }

    [TestMethod]
    public void Scan_CdataWithMarkupInside_IsOneToken()
    {
        var tokens = XmlScanner.Scan("<r><![CDATA[<a> ]] > ]]></r>");

        Assert.AreEqual("<![CDATA[<a> ]] > ]]>", tokens[1].Text);
        Assert.AreEqual(XmlTokenKind.Markup, tokens[1].Kind);
    }

    [TestMethod]
    public void Scan_ProcessingInstructionWithAngleBracket_IsOneToken()
    {
        var tokens = XmlScanner.Scan("<?a b>c?><r/>");

        Assert.AreEqual("<?a b>c?>", tokens[0].Text);
        Assert.AreEqual("<r/>", tokens[1].Text);
    }

    [TestMethod]
    public void Scan_GreaterThanInsideAttributeValue_DoesNotEndTheTag()
    {
        var tokens = XmlScanner.Scan("<a x=\"1>2\" y='3>4'>t</a>");

        Assert.AreEqual("<a x=\"1>2\" y='3>4'>", tokens[0].Text);
        Assert.AreEqual(XmlTokenKind.StartTag, tokens[0].Kind);
    }

    [TestMethod]
    public void Scan_QuoteOfOtherKindInsideValue_DoesNotCloseTheValue()
    {
        var tokens = XmlScanner.Scan("<a x=\"it's>\" y='say \"a>\"'/>");

        Assert.AreEqual(1, tokens.Count);
        Assert.AreEqual(XmlTokenKind.EmptyTag, tokens[0].Kind);
    }

    [TestMethod]
    public void Scan_EmptyText_GivesNoTokens()
    {
        Assert.AreEqual(0, XmlScanner.Scan(string.Empty).Count);
    }

    [TestMethod]
    public void Scan_TrailingText_IsAToken()
    {
        var tokens = XmlScanner.Scan("<a/>\n\n");

        Assert.AreEqual("\n\n", tokens[1].Text);
    }
}
