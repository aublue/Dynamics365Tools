// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests;

[TestClass]
public sealed class TagPartsTests
{
    [TestMethod]
    public void Parse_NameAttributesAndSuffix()
    {
        var tag = TagParts.Parse("<Item b=\"2\" a='1' />");

        Assert.AreEqual("Item", tag.Name);
        CollectionAssert.AreEqual(new[] { "b", "a" }, tag.Attributes.Select(attribute => attribute.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "b=\"2\"", "a='1'" }, tag.Attributes.Select(attribute => attribute.Text).ToArray());
        Assert.AreEqual(" />", tag.Suffix);
    }

    [TestMethod]
    [DataRow("<a>", "a", ">")]
    [DataRow("<a/>", "a", "/>")]
    [DataRow("<a\n>", "a", "\n>")]
    [DataRow("<ns:a\t/>", "ns:a", "\t/>")]
    public void Parse_WithoutAttributes(string text, string name, string suffix)
    {
        var tag = TagParts.Parse(text);

        Assert.AreEqual(name, tag.Name);
        Assert.AreEqual(0, tag.Attributes.Count);
        Assert.AreEqual(suffix, tag.Suffix);
    }

    [TestMethod]
    public void Parse_SpacesAroundEquals_AndNewlineSeparators()
    {
        var tag = TagParts.Parse("<a\n  x = \"1>\"\n  y\t=\t'2'>");

        CollectionAssert.AreEqual(new[] { "x", "y" }, tag.Attributes.Select(attribute => attribute.Name).ToArray());
        Assert.AreEqual("1>", tag.ValueOf("x"));
        Assert.AreEqual("2", tag.ValueOf("y"));
        Assert.AreEqual(">", tag.Suffix);
    }

    [TestMethod]
    public void ValueOf_UnknownAttribute_IsNull()
    {
        Assert.IsNull(TagParts.Parse("<a x=\"1\"/>").ValueOf("y"));
    }

    [TestMethod]
    public void Value_KeepsQuotesInsideTheValue()
    {
        Assert.AreEqual("it's", TagParts.Parse("<a x=\"it's\"/>").ValueOf("x"));
        Assert.AreEqual("a=\"b\"", TagParts.Parse("<a x='a=\"b\"'/>").ValueOf("x"));
        Assert.AreEqual(string.Empty, TagParts.Parse("<a x=\"\"/>").ValueOf("x"));
    }

    [TestMethod]
    [DataRow("xmlns", true)]
    [DataRow("xmlns:xsi", true)]
    [DataRow("xmlnsx", false)]
    [DataRow("version", false)]
    public void IsNamespace(string name, bool expected)
    {
        Assert.AreEqual(expected, new TagAttribute(name, name + "=\"1\"").IsNamespace);
    }

    [TestMethod]
    public void Sorted_AlreadySorted_ReturnsTheOriginalTextUntouched()
    {
        const string Tag = "<a\n  a=\"1\"\n  b=\"2\"\n/>";

        Assert.AreEqual(Tag, TagParts.Parse(Tag).Sorted(Tag));
    }

    [TestMethod]
    public void Sorted_OrdersByOrdinalName_AndKeepsSuffix()
    {
        const string Tag = "<a b=\"1\" B=\"2\" a=\"3\" />";

        Assert.AreEqual("<a B=\"2\" a=\"3\" b=\"1\" />", TagParts.Parse(Tag).Sorted(Tag));
    }

    [TestMethod]
    public void Sorted_NamespaceDeclarationsComeFirstInOriginalOrder()
    {
        const string Tag = "<r z=\"1\" xmlns:z=\"u2\" a=\"2\" xmlns:a=\"u1\" xmlns=\"u0\">";

        Assert.AreEqual("<r xmlns:z=\"u2\" xmlns:a=\"u1\" xmlns=\"u0\" a=\"2\" z=\"1\">", TagParts.Parse(Tag).Sorted(Tag));
    }

    [TestMethod]
    public void Sorted_KeepsValuesWithGreaterThanAndQuotes()
    {
        const string Tag = "<a z=\"1>2\" y='it\"s'/>";

        Assert.AreEqual("<a y='it\"s' z=\"1>2\"/>", TagParts.Parse(Tag).Sorted(Tag));
    }

    [TestMethod]
    public void Sorted_NamespaceDeclarationsStayBeforeUppercaseAttributes()
    {
        const string Tag = "<r A=\"1\" Z=\"2\" xmlns:x=\"u\">";

        Assert.AreEqual("<r xmlns:x=\"u\" A=\"1\" Z=\"2\">", TagParts.Parse(Tag).Sorted(Tag));
    }
}
